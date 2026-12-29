package com.crhissjmc.minimixer

import android.content.Context
import android.net.ConnectivityManager
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.SocketTimeoutException

data class Pc(val id: String, val name: String, val host: String, val port: Int)

const val PORT = 8765

class Lan(context: Context) {
    private val cm = context.getSystemService(ConnectivityManager::class.java)

    /** Red Wi-Fi (o cable), aunque el celular esté usando los datos móviles o una VPN para internet. */
    @Suppress("DEPRECATION")
    fun network(): Network? = cm.allNetworks.firstOrNull { n ->
        cm.getNetworkCapabilities(n)?.let {
            (it.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || it.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))
                && !it.hasTransport(NetworkCapabilities.TRANSPORT_VPN)
        } == true
    }

    /**
     * Pregunta por UDP qué PC tienen Mini-Mixer. Con [sweep] pregunta además dirección por dirección,
     * porque algunos routers no dejan pasar la difusión entre dispositivos Wi-Fi.
     */
    fun search(millis: Int, sweep: Boolean, found: (Pc) -> Boolean) {
        val network = network() ?: return
        val link = cm.getLinkProperties(network) ?: return
        DatagramSocket().use { socket ->
            network.bindSocket(socket)
            socket.broadcast = true
            val question = "MINIMIXER?".toByteArray()
            for (address in targets(link, sweep))
                runCatching { socket.send(DatagramPacket(question, question.size, address, PORT)) }

            val end = System.nanoTime() + millis * 1_000_000L
            val buffer = ByteArray(1024)
            while (true) {
                val left = ((end - System.nanoTime()) / 1_000_000).toInt()
                if (left <= 0) return
                socket.soTimeout = left
                val packet = DatagramPacket(buffer, buffer.size)
                try { socket.receive(packet) } catch (e: SocketTimeoutException) { return }
                val pc = runCatching {
                    val o = JSONObject(String(packet.data, 0, packet.length))
                    require(o.getString("t") == "minimixer")
                    Pc(o.getString("id"), o.getString("name").take(40), packet.address.hostAddress!!, o.getInt("port"))
                }.getOrNull() ?: continue
                if (found(pc)) return
            }
        }
    }

    private fun targets(link: LinkProperties, sweep: Boolean): List<InetAddress> {
        val list = mutableListOf<InetAddress>(InetAddress.getByName("255.255.255.255"))
        for (a in link.linkAddresses) {
            val ip = a.address as? Inet4Address ?: continue
            val value = ip.address.fold(0) { acc, b -> acc shl 8 or (b.toInt() and 255) }
            fun address(v: Int) = InetAddress.getByAddress(byteArrayOf((v ushr 24).toByte(), (v ushr 16).toByte(), (v ushr 8).toByte(), v.toByte()))
            if (a.prefixLength in 1..30) list += address(value or (-1 ushr a.prefixLength))
            if (sweep) (1..254).mapTo(list) { address(value and 0xFF.inv() or it) }
        }
        return list
    }
}
