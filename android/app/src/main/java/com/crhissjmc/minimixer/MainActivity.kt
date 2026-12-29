package com.crhissjmc.minimixer

import android.os.Bundle
import android.view.KeyEvent
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

class MainActivity : ComponentActivity() {
    private val link: Link by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            val theme = link.state?.theme ?: ThemeState()
            LaunchedEffect(theme.light, theme.bg) {
                val clear = android.graphics.Color.TRANSPARENT
                val bars = if (theme.light) SystemBarStyle.light(clear, clear) else SystemBarStyle.dark(clear)
                enableEdgeToEdge(bars, bars)
                window.decorView.setBackgroundColor(theme.bg.toArgb())
            }
            MaterialTheme(if (theme.light) lightColorScheme(primary = theme.accent) else darkColorScheme(primary = theme.accent)) {
                CompositionLocalProvider(LocalTheme provides theme) {
                    // Sin el interlineado fijo de Material: los textos pequeños quedaban muy separados
                    CompositionLocalProvider(LocalTextStyle provides TextStyle.Default) { Box(Modifier.fillMaxSize().background(theme.bg).safeDrawingPadding()) { Root(link) } }
                }
            }
        }
    }

    // Conectado sólo mientras se ve: al volver entra en un instante y en segundo plano no gasta batería
    override fun onStart() { super.onStart(); link.start() }
    override fun onStop() { if (!isChangingConfigurations) link.stop(); super.onStop() }

    override fun onKeyDown(code: Int, event: KeyEvent): Boolean {
        val step = when (code) { KeyEvent.KEYCODE_VOLUME_UP -> 2.0; KeyEvent.KEYCODE_VOLUME_DOWN -> -2.0; else -> 0.0 }
        if (step == 0.0 || link.phase != Phase.Online) return super.onKeyDown(code, event)
        link.nudge(step)
        return true
    }
}

@Composable
private fun Root(link: Link) {
    val state = link.state
    when (val p = link.phase) {
        is Phase.Choose -> Choose(link, p.message)
        is Phase.Pairing -> Pairing(link, p)
        // Si ya hubo conexión se deja el mezclador a la vista, atenuado, mientras se recupera
        is Phase.Connecting -> if (state != null && !p.slow) MixerScreen(link, state, false) else Connecting(link, p)
        Phase.Online -> if (state != null) MixerScreen(link, state, true)
    }
}

@Composable
private fun Page(content: @Composable () -> Unit) {
    Box(Modifier.fillMaxSize().verticalScroll(rememberScrollState()), Alignment.TopCenter) {
        Column(Modifier.widthIn(max = 460.dp).fillMaxWidth().padding(24.dp), Arrangement.spacedBy(14.dp)) {
            Title(26)
            content()
        }
    }
}

@Composable
private fun Choose(link: Link, message: String?) {
    val t = LocalTheme.current
    var address by rememberSaveable { mutableStateOf("") }
    var manual by rememberSaveable { mutableStateOf(false) }
    val shape = RoundedCornerShape(10.dp)
    Page {
        if (message != null) Text(message, Modifier.fillMaxWidth().clip(shape).background(lerp(t.bg, MuteRed, .3f)).padding(12.dp), t.text, 14.sp)
        Text("Elige tu PC", color = t.text, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        link.found.forEach { pc ->
            Row(Modifier.fillMaxWidth().clip(shape).background(t.panel).border(1.dp, t.accent, shape).clickable { link.pair(pc) }.padding(16.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(pc.name, color = t.text, fontSize = 17.sp, fontWeight = FontWeight.SemiBold)
                    Text(pc.host, color = t.dim, fontSize = 13.sp)
                }
                Text("Conectar", color = t.accent, fontWeight = FontWeight.Bold)
            }
        }
        Text(if (link.found.isEmpty()) "Buscando en tu Wi-Fi…\n\nEn el PC, abre Mini-Mixer › Celular y marca «Permitir el control desde el celular»." else "Se empareja una sola vez.", color = t.dim, fontSize = 14.sp)
        if (!manual) Chip("Escribir la dirección", false) { manual = true }
        else {
            Text("Dirección que aparece en Mini-Mixer › Celular", color = t.dim, fontSize = 13.sp)
            BasicTextField(address, { address = it }, Modifier.fillMaxWidth().clip(shape).background(t.panel).border(1.dp, t.line, shape).padding(14.dp),
                textStyle = TextStyle(t.text, 16.sp), singleLine = true, cursorBrush = SolidColor(t.accent),
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go), keyboardActions = KeyboardActions(onGo = { link.pair(address) }))
            Chip("Conectar", true) { link.pair(address) }
        }
    }
}

@Composable
private fun Pairing(link: Link, p: Phase.Pairing) {
    val t = LocalTheme.current
    Page {
        Text(if (p.code == null) "Conectando con ${p.pc}…" else "Acepta en ${p.pc}", color = t.text, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        if (p.code != null) {
            Text(p.code.take(3) + " " + p.code.drop(3), Modifier.fillMaxWidth().padding(vertical = 10.dp), t.accent, 46.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.Center)
            Text("En el PC ha salido un aviso. Si muestra este mismo número, pulsa «Permitir».", color = t.dim, fontSize = 15.sp)
        }
        Chip("Cancelar", false) { link.cancelPairing() }
    }
}

@Composable
private fun Connecting(link: Link, p: Phase.Connecting) {
    val t = LocalTheme.current
    var sure by rememberSaveable { mutableStateOf(false) }
    Page {
        Text("Conectando con ${p.pc}…", color = t.text, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        if (p.slow) {
            Text("No lo encuentro. Comprueba que el PC está encendido con Mini-Mixer abierto y que el celular está en el mismo Wi-Fi. Entrará solo en cuanto aparezca.", color = t.dim, fontSize = 15.sp)
            if (!sure) Chip("Olvidar este PC", false) { sure = true }
            else Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Chip("Sí, olvidar", true, alert = true) { link.forget() }; Chip("Cancelar", false) { sure = false } }
        }
    }
}
