package com.crhissjmc.minimixer

import android.app.Application
import android.content.Context
import android.graphics.BitmapFactory
import android.os.Build
import android.util.Base64
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.security.SecureRandom
import java.util.concurrent.TimeUnit

sealed interface Phase {
    /** Sin emparejar: lista de PC encontrados. */
    data class Choose(val message: String? = null) : Phase
    data class Pairing(val pc: String, val code: String?) : Phase
    /** Emparejado; [slow] = lleva un rato sin encontrarlo. */
    data class Connecting(val pc: String, val slow: Boolean) : Phase
    data object Online : Phase
}

/** Conexión con el PC y estado que pinta la pantalla. Todo lo observable se toca sólo en el hilo principal. */
class Link(app: Application) : AndroidViewModel(app) {
    private val prefs = app.getSharedPreferences("pc", Context.MODE_PRIVATE)
    private val lan = Lan(app)

    var phase by mutableStateOf<Phase>(Phase.Choose()); private set
    var state by mutableStateOf<MixerState?>(null); private set
    val found = mutableStateListOf<Pc>()
    val icons = mutableStateMapOf<String, ImageBitmap>()
    val levels = mutableStateMapOf<String, Float>()
    val expanded = mutableStateMapOf<String, Boolean>()

    private var loop: Job? = null
    private var socket: WebSocket? = null

    // ---------------- Ciclo de vida ----------------

    fun start() {
        if (loop?.isActive == true) return
        loop = viewModelScope.launch { if (prefs.contains("key")) stayConnected() else browse() }
    }

    fun stop() {
        loop?.cancel()
        loop = null
        socket?.cancel()
        socket = null
    }

    private fun restart() { stop(); start() }

    fun forget() {
        prefs.edit().clear().apply()
        state = null; icons.clear(); levels.clear(); expanded.clear(); found.clear()
        phase = Phase.Choose()
        restart()
    }

    // ---------------- Buscar y emparejar ----------------

    private suspend fun browse() {
        if (phase !is Phase.Choose) phase = Phase.Choose()
        var round = 0
        while (true) {
            val seen = mutableListOf<Pc>()
            withContext(Dispatchers.IO) { runCatching { lan.search(1500, sweep = round % 3 == 1) { seen += it; false } } }
            for (pc in seen) {
                val i = found.indexOfFirst { it.id == pc.id }
                if (i < 0) found += pc else if (found[i] != pc) found[i] = pc
            }
            round++
            delay(1200)
        }
    }

    fun pair(host: String) {
        val (name, port) = host.trim().removePrefix("http://").substringBefore('/').let {
            it.substringBefore(':') to (it.substringAfter(':', "").toIntOrNull() ?: PORT)
        }
        if (name.isNotEmpty()) pair(Pc("", name, name, port))
    }

    fun pair(pc: Pc) {
        stop()
        phase = Phase.Pairing(pc.name, null)
        loop = viewModelScope.launch {
            val error = try { doPair(pc) } catch (e: CancellationException) { throw e } catch (e: Exception) { "No se pudo conectar con ${pc.name}." }
            if (error == null) stayConnected() else { phase = Phase.Choose(error); browse() }
        }
    }

    fun cancelPairing() { stop(); phase = Phase.Choose(); start() }

    /** @return null si salió bien, o el motivo. */
    private suspend fun doPair(pc: Pc): String? {
        val c = open(pc.host, pc.port) ?: return "No se pudo conectar con ${pc.name}. Comprueba que Mini-Mixer está abierto y con el control desde el celular activado."
        try {
            val hello = c.next(8000) ?: return "El PC no respondió."
            val exchange = PairingExchange()
            c.send(JSONObject().put("t", "pair").put("name", deviceName()))
            val commit = c.next(8000) ?: return "El PC no respondió."
            if (commit.getString("t") == "busy") return "El PC está ocupado con otra petición. Espera unos segundos y prueba otra vez."
            c.send(JSONObject().put("t", "key").put("pub", Base64.encodeToString(exchange.publicKey, Base64.NO_WRAP)))
            val key = c.next(8000) ?: return "El PC no respondió."
            val (code, secret) = exchange.complete(Base64.decode(key.getString("pub"), Base64.DEFAULT), commit.getString("h"))
            phase = Phase.Pairing(hello.optString("name", pc.name), code)

            val answer = c.next(70_000)
            return when (answer?.optString("t")) {
                "paired" -> {
                    prefs.edit().putString("id", hello.getString("id")).putString("name", hello.optString("name", pc.name))
                        .putString("host", pc.host).putInt("port", pc.port)
                        .putString("dev", answer.getString("dev")).putString("key", secret).apply()
                    null
                }
                "rejected" -> "No se permitió en el PC."
                else -> "Nadie respondió al aviso en el PC. Prueba otra vez."
            }
        } finally { c.close() }
    }

    // ---------------- Conexión permanente ----------------

    private suspend fun stayConnected() {
        val name = prefs.getString("name", "") ?: ""
        val since = System.nanoTime()
        var lost = since
        var round = 0
        while (true) {
            if (phase == Phase.Online) lost = System.nanoTime()
            phase = Phase.Connecting(name, System.nanoTime() - lost > 6_000_000_000L)

            // Primero la última dirección conocida (lo normal: entra al instante); si no está ahí, buscarlo
            var c = login(prefs.getString("host", "")!!, prefs.getInt("port", PORT))
            if (c == null) {
                val id = prefs.getString("id", "")
                var pc: Pc? = null
                withContext(Dispatchers.IO) {
                    runCatching { lan.search(1500, sweep = round % 3 == 1) { if (it.id == id) { pc = it; true } else false } }
                }
                pc?.let { p ->
                    c = login(p.host, p.port)
                    if (c != null) prefs.edit().putString("host", p.host).putInt("port", p.port).apply()
                }
            }
            if (!prefs.contains("key")) return // el PC lo quitó de la lista (ver login)
            val connection = c
            if (connection != null) {
                try { run(connection) } finally { connection.close(); socket = null }
                round = 0
            } else round++
            delay(if (round < 3) 300 else 1500)
        }
    }

    /** Se identifica y comprueba que al otro lado está de verdad el PC emparejado. */
    private suspend fun login(host: String, port: Int): Conn? {
        if (host.isEmpty()) return null
        val c = open(host, port) ?: return null
        var ok = false
        try {
            val key = prefs.getString("key", "")!!
            val hello = c.next(5000) ?: return null
            if (hello.optString("id") != prefs.getString("id", "")) return null
            val challenge = ByteArray(16).also { SecureRandom().nextBytes(it) }.joinToString("") { "%02x".format(it) }
            c.send(JSONObject().put("t", "auth").put("dev", prefs.getString("dev", "")).put("name", deviceName())
                .put("mac", hmacHex(key, hello.getString("nonce"))).put("cn", challenge))
            val answer = c.next(5000) ?: return null
            if (answer.optString("t") == "denied") {
                forgetKey()
                return null
            }
            ok = answer.optString("t") == "ok" && sameText(answer.optString("mac"), hmacHex(key, "server:$challenge"))
            return if (ok) c else null
        } catch (e: org.json.JSONException) { return null }
        finally { if (!ok) c.close() }
    }

    private fun forgetKey() {
        prefs.edit().clear().apply()
        state = null
        phase = Phase.Choose("El PC quitó este celular de su lista. Empareja otra vez.")
        viewModelScope.launch { stop(); start() }
    }

    private suspend fun run(c: Conn) {
        socket = c.ws
        val sender = viewModelScope.launch {
            var ping = 0
            while (isActive) { // como mucho un envío cada 40 ms por control
                if (pending.isNotEmpty()) { pending.values.forEach(c::send); pending.clear() }
                if (++ping % 125 == 0) c.send(JSONObject().put("t", "ping"))
                delay(40)
            }
        }
        try {
            while (true) {
                val m = c.next(20_000) ?: if (c.closed) return else continue
                when (m.optString("t")) {
                    "state" -> {
                        val s = withContext(Dispatchers.Default) { runCatching { MixerState.parse(m) }.getOrNull() } ?: continue
                        state = s
                        phase = Phase.Online
                        val ids = s.apps.map { it.id }.toSet()
                        expanded.keys.retainAll(ids)
                    }
                    "m" -> m.getJSONObject("v").let { v -> v.keys().forEach { levels[it] = v.getDouble(it).toFloat() } }
                    "icon" -> {
                        val image = withContext(Dispatchers.Default) {
                            runCatching { Base64.decode(m.getString("d"), Base64.DEFAULT).let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() } }.getOrNull()
                        }
                        if (image != null) icons[m.getString("id")] = image
                    }
                }
            }
        } finally { sender.cancel(); pending.clear() }
    }

    // ---------------- Cambios hechos en el celular ----------------

    private val pending = LinkedHashMap<String, JSONObject>()
    /** Valor recién tocado: manda sobre el del PC hasta que éste lo confirma, para que el control no dé saltos. */
    private val local = mutableStateMapOf<String, Any>()
    private val expiry = HashMap<String, Job>()

    fun set(id: String, p: String, v: Any, index: Int? = null) {
        val k = "$id/$p/${index ?: ""}"
        local[k] = v
        expiry[k]?.cancel()
        expiry[k] = viewModelScope.launch { delay(500); local.remove(k); expiry.remove(k) }
        if (phase != Phase.Online) return
        pending[k] = JSONObject().put("t", "set").put("id", id).put("p", p).put("v", v).apply { if (index != null) put("i", index) }
    }

    @Suppress("UNCHECKED_CAST")
    fun <T : Any> value(id: String, p: String, fromPc: T, index: Int? = null): T = local["$id/$p/${index ?: ""}"] as T? ?: fromPc

    /** Botones de volumen del celular = volumen general. */
    fun nudge(step: Double) {
        val mix = state?.mix ?: return
        set("mix", "gain", (value("mix", "gain", mix.gain) + step).coerceIn(0.0, 100.0))
    }

    // ---------------- WebSocket ----------------

    private inner class Conn : WebSocketListener() {
        lateinit var ws: WebSocket
        val opened = CompletableDeferred<Boolean>()
        private val inbox = Channel<JSONObject>(Channel.UNLIMITED)
        @Volatile var closed = false

        fun send(o: JSONObject) { ws.send(o.toString()) }
        /** Siguiente mensaje; null si se cerró o pasó el tiempo. */
        suspend fun next(millis: Long): JSONObject? = withTimeoutOrNull(millis) { inbox.receiveCatching().getOrNull() }
        fun close() { ws.close(1000, null); end() }
        private fun end() { closed = true; opened.complete(false); inbox.close() }

        override fun onOpen(webSocket: WebSocket, response: Response) { opened.complete(true) }
        override fun onMessage(webSocket: WebSocket, text: String) { runCatching { JSONObject(text) }.getOrNull()?.let { inbox.trySend(it) } }
        override fun onClosing(webSocket: WebSocket, code: Int, reason: String) { webSocket.close(1000, null); end() }
        override fun onClosed(webSocket: WebSocket, code: Int, reason: String) = end()
        override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) = end()
    }

    private suspend fun open(host: String, port: Int): Conn? {
        val client = http.newBuilder().apply { lan.network()?.let { socketFactory(it.socketFactory) } }.build()
        val request = runCatching {
            Request.Builder().url("http://$host:$port/ws").header("Origin", "http://$host:$port").build()
        }.getOrNull() ?: return null
        val c = Conn()
        c.ws = client.newWebSocket(request, c)
        try {
            if (c.opened.await()) return c
        } catch (e: CancellationException) { c.ws.cancel(); throw e }
        c.ws.cancel()
        return null
    }

    private fun deviceName(): String {
        val maker = Build.MANUFACTURER.replaceFirstChar { it.uppercase() }
        return (if (Build.MODEL.startsWith(maker, ignoreCase = true)) Build.MODEL else "$maker ${Build.MODEL}").take(24)
    }

    private companion object {
        val http: OkHttpClient = OkHttpClient.Builder()
            .connectTimeout(2500, TimeUnit.MILLISECONDS).readTimeout(0, TimeUnit.MILLISECONDS)
            .pingInterval(5, TimeUnit.SECONDS).build()
    }
}
