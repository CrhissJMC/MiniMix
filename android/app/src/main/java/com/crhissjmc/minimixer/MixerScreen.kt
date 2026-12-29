package com.crhissjmc.minimixer

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.graphics.Shadow
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.PI
import kotlin.math.roundToInt
import kotlin.math.sin

@Composable
fun MixerScreen(link: Link, s: MixerState, online: Boolean) {
    val t = LocalTheme.current
    BoxWithConstraints(Modifier.fillMaxSize()) {
        // Mismo criterio que la ventana del PC: si cabe, todo junto; si no, una sección cada vez (sin deslizar la
        // página, para que mover un fader o una perilla no se confunda con desplazarse)
        val wide = maxWidth >= 840.dp && maxHeight >= 520.dp
        val tabs = if (wide) listOf("Mezclador", "Temas", "Configuración") else listOf("Aplicaciones", "Hardware Out", "Temas", "Ajustes")
        var tab by rememberSaveable(wide) { mutableIntStateOf(0) }

        Column(Modifier.fillMaxSize().padding(horizontal = 10.dp)) {
            Row(Modifier.fillMaxWidth().padding(top = 6.dp, bottom = 2.dp), verticalAlignment = Alignment.CenterVertically) {
                Title(20)
                Spacer(Modifier.weight(1f))
                Box(Modifier.size(8.dp).background(if (online) Color(0xFF4CD08A) else Color(0xFFE2B03C), RoundedCornerShape(4.dp)))
                Text(if (online) s.format else "Reconectando…", Modifier.padding(start = 6.dp), t.dim, 11.sp)
            }
            Row(Modifier.fillMaxWidth()) {
                tabs.forEachIndexed { i, name ->
                    Column(Modifier.clickable(role = Role.Tab) { tab = i }.padding(horizontal = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(name, Modifier.padding(vertical = 10.dp), if (i == tab) t.accent else t.dim, 13.sp, fontWeight = FontWeight.SemiBold)
                        Box(Modifier.width(56.dp).height(2.dp).background(if (i == tab) t.accent else Color.Transparent))
                    }
                }
            }
            Box(Modifier.fillMaxWidth().height(1.dp).background(t.line))
            Box(Modifier.weight(1f).fillMaxWidth().alpha(if (online) 1f else .5f)) {
                when (tabs[tab]) {
                    "Mezclador" -> Row(Modifier.fillMaxSize()) {
                        Hardware(link, s, Modifier.width(440.dp))
                        Spacer(Modifier.width(8.dp))
                        Applications(link, s, Modifier.weight(1f))
                    }
                    "Aplicaciones" -> Applications(link, s, Modifier.fillMaxSize())
                    "Hardware Out" -> Hardware(link, s, Modifier.fillMaxSize())
                    "Temas" -> Themes(link, s)
                    else -> Settings(link, s)
                }
            }
        }
    }
}

@Composable
fun Title(size: Int) {
    val t = LocalTheme.current
    Text("MINI-MIXER", color = t.accent, style = TextStyle(fontSize = size.sp, fontWeight = FontWeight.Bold,
        shadow = if (t.bloom > .01f) Shadow(t.accent.copy(alpha = .4f + t.bloom * .6f), blurRadius = 10 + 40 * t.bloom) else null))
}

@Composable
private fun Section(title: String, modifier: Modifier = Modifier, action: (@Composable () -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape((t.radius / 2).dp)
    Column(modifier.clip(shape).background(lerp(t.bg, t.text, .045f)).border(1.dp, t.line, shape).padding(8.dp)) {
        Box(Modifier.fillMaxWidth().padding(bottom = 6.dp)) {
            Text(title, Modifier.align(Alignment.Center), t.dim, 12.sp, fontWeight = FontWeight.Bold)
            Box(Modifier.align(Alignment.CenterEnd)) { action?.invoke() }
        }
        content()
    }
}

@Composable
private fun Warning(text: String, color: Color = Color(0xFFE2B03C)) { if (text.isNotEmpty()) Text("⚠ $text", Modifier.padding(top = 4.dp), color, 11.sp) }

// ============================ MixSalidas + aplicaciones ============================

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Applications(link: Link, s: MixerState, modifier: Modifier) {
    val t = LocalTheme.current
    val m = s.mix
    Column(modifier.verticalScroll(rememberScrollState()).padding(vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Section("MIXSALIDAS · salida virtual de Windows") {
            val shape = RoundedCornerShape((t.radius * .35f).dp)
            Column(Modifier.fillMaxWidth().clip(shape).background(lerp(t.bg, t.text, .09f)).border(1.dp, t.accent, shape).padding(10.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(m.title, Modifier.padding(end = 10.dp), t.accent, 13.sp, fontWeight = FontWeight.Bold)
                    Picker(m.devices, link.value("mix", "device", m.device), Modifier.weight(1f)) { link.set("mix", "device", it) }
                }
                val gain = link.value("mix", "gain", m.gain); val mute = link.value("mix", "mute", m.mute)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    HSlider("Volumen general", gain, 0.0, 100.0, Modifier.weight(1f)) { link.set("mix", "gain", it) }
                    Text("${gain.roundToInt()}%", Modifier.width(48.dp), t.accent, 15.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.End)
                    Spacer(Modifier.width(8.dp))
                    Chip("Mute", mute, alert = true) { link.set("mix", "mute", !mute) }
                }
                Meter({ link.levels["mix"] ?: 0f }, Modifier.fillMaxWidth().height(5.dp))
                FlowRow(Modifier.padding(top = 8.dp), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text("Apps nuevas →", Modifier.align(Alignment.CenterVertically), t.dim, 12.sp)
                    Routes(link, "mix", m.names, m.routes, false)
                }
                Text(m.hint, Modifier.padding(top = 6.dp), t.dim, 10.sp)
                Warning(m.status)
            }
        }
        Section("APLICACIONES", action = {
            if (link.expanded.isNotEmpty()) Text("minimizar todas", Modifier.clip(RoundedCornerShape(5.dp)).clickable { link.expanded.clear() }.padding(6.dp), t.dim, 11.sp)
        }) {
            if (s.apps.isEmpty()) Text("Ninguna aplicación está usando el audio del PC.", Modifier.padding(8.dp), t.dim, 13.sp)
            else Deck(link, s)
        }
    }
}

@Composable
private fun Routes(link: Link, id: String, names: List<String>, values: List<Boolean>, onStrip: Boolean) {
    names.forEachIndexed { i, n ->
        val on = link.value(id, "route", values.getOrElse(i) { false }, i)
        Chip("▸$n", on, onStrip = onStrip) { link.set(id, "route", !on, i) }
    }
}

/** Panel tipo Stream Deck: teclas arriba (con los huecos rellenos) y las apps abiertas debajo, en la franja de color. */
@Composable
private fun Deck(link: Link, s: MixerState) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape((t.radius + 4).dp)
    val body = lerp(t.bg, if (t.light) t.text else Color.Black, if (t.light) .10f else .35f)
    BoxWithConstraints(Modifier.fillMaxWidth().clip(shape).background(body).border(1.dp, t.line, shape).padding(10.dp)) {
        val gap = 10.dp
        val columns = ((maxWidth + gap) / (96.dp + gap)).toInt().coerceAtLeast(2)
        val size = (maxWidth - gap * (columns - 1)) / columns
        val keys = s.apps.filter { link.expanded[it.id] != true }
        val open = s.apps.filter { link.expanded[it.id] == true }
        Column(verticalArrangement = Arrangement.spacedBy(gap)) {
            keys.chunked(columns).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(gap)) {
                    row.forEach { Key(link, it, size.coerceAtMost(130.dp), Modifier.weight(1f)) }
                    val free = columns - row.size
                    if (free > 0) {
                        if (t.fills.getOrNull(t.fill) == "Ondas") Waves(Modifier.weight(free.toFloat()).height(size.coerceAtMost(130.dp)))
                        else repeat(free) { Ghost((row.size + it + .5f) / columns, Modifier.weight(1f).height(size.coerceAtMost(130.dp))) }
                    }
                }
            }
            open.forEach { Strip(link, it, s.mix.names) }
        }
    }
}

@Composable
private fun Icon(link: Link, id: String, size: Dp, dimmed: Boolean) {
    val image = link.icons[id]
    Box(Modifier.size(size).alpha(if (dimmed) .4f else 1f), Alignment.Center) {
        if (image != null) Image(image, null, Modifier.fillMaxSize())
        else Canvas(Modifier.fillMaxSize(.72f)) { speaker(Color.White, false) }
    }
}

@Composable
private fun Key(link: Link, a: App, height: Dp, modifier: Modifier) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape(t.radius.dp)
    val gain = link.value(a.id, "gain", a.gain); val mute = link.value(a.id, "mute", a.mute)
    Column(modifier.height(height).glow(t.accent, t.bloom * .5f, t.radius.dp).clip(shape)
        .background(Brush.linearGradient(listOf(a.key1, a.key2)))
        .border(2.dp, if (mute) MuteRed else Color.White.copy(alpha = .25f), shape)
        .clickable(onClickLabel = "Abrir ${a.title}") { link.expanded[a.id] = true }.padding(start = 4.dp, end = 6.dp, top = 8.dp, bottom = 2.dp),
        horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.weight(1f), Alignment.Center) { Icon(link, a.id, (height.value * .4f).dp, mute) }
        Text(a.title, color = Color.White, fontSize = 10.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Row(verticalAlignment = Alignment.CenterVertically) {
            SpeakerButton(mute, Color.White, 32.dp, 16.dp) { link.set(a.id, "mute", !mute) }
            Box(Modifier.weight(1f).height(3.dp).clip(RoundedCornerShape(2.dp)).background(Color.White.copy(alpha = .31f))) {
                Box(Modifier.fillMaxWidth((gain / 100).toFloat()).fillMaxHeight().background(Color.White))
            }
            Text("${gain.roundToInt()}%", Modifier.padding(start = 4.dp), Color.White, 11.sp, fontWeight = FontWeight.Bold)
        }
    }
}

@Composable
private fun Ghost(position: Float, modifier: Modifier) {
    val t = LocalTheme.current
    val fill = t.fills.getOrNull(t.fill)
    if (fill == "Nada") { Spacer(modifier); return }
    val shape = RoundedCornerShape(t.radius.dp)
    val c = lerp(t.g1, t.g2, position)
    if (fill == "Teclas apagadas") Box(modifier.clip(shape).background(lerp(t.bg, t.text, .09f)).border(1.dp, t.line, shape))
    else Box(modifier.clip(shape).background(Brush.linearGradient(listOf(c.copy(alpha = .5f), c.copy(alpha = .1f)))).border(1.5.dp, c.copy(alpha = .55f), shape))
}

@Composable
private fun Waves(modifier: Modifier) {
    val t = LocalTheme.current
    Canvas(modifier) {
        for (k in 0 until 5) {
            val p = Path()
            var x = 0f
            while (x <= size.width) {
                val y = size.height / 2 + sin(PI * x / size.width).toFloat() * size.height * (.42f - k * .07f) * sin(x / density / (30 + k * 8) + k * 1.1f)
                if (x == 0f) p.moveTo(x, y) else p.lineTo(x, y)
                x += 4
            }
            val alpha = .95f - k * .15f
            drawPath(p, Brush.horizontalGradient(listOf(t.g1.copy(alpha = alpha), t.g2.copy(alpha = alpha))), style = Stroke((2.4f - k * .3f) * density))
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Strip(link: Link, a: App, names: List<String>) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape(t.radius.dp)
    val gain = link.value(a.id, "gain", a.gain); val mute = link.value(a.id, "mute", a.mute)
    Row(Modifier.fillMaxWidth().glow(lerp(t.g1, t.g2, .5f), t.bloom, t.radius.dp).clip(shape).background(Brush.horizontalGradient(listOf(t.g1, t.g2)))
        .clickable(onClickLabel = "Minimizar ${a.title}") { link.expanded.remove(a.id) }.padding(12.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(link, a.id, 46.dp, mute)
        Column(Modifier.weight(1f).padding(start = 12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(a.title, Modifier.weight(1f), Color.White, 14.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text("${gain.roundToInt()}%  ⌄", color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.Bold)
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                SpeakerButton(mute, Color.White, 38.dp, 22.dp) { link.set(a.id, "mute", !mute) }
                HSlider("Volumen de ${a.title}", gain, 0.0, 100.0, Modifier.weight(1f), onStrip = true) { link.set(a.id, "gain", it) }
            }
            Meter({ link.levels[a.id] ?: 0f }, Modifier.fillMaxWidth().padding(start = 38.dp).height(3.dp), plain = true)
            if (a.canRoute) FlowRow(Modifier.padding(start = 38.dp, top = 8.dp), horizontalArrangement = Arrangement.spacedBy(6.dp)) { Routes(link, a.id, names, a.routes, true) }
            Warning(a.status, Color.White)
        }
    }
}

// ============================ A1 / A2 / A3 ============================

@Composable
private fun Hardware(link: Link, s: MixerState, modifier: Modifier) {
    BoxWithConstraints(modifier.padding(vertical = 8.dp)) {
        // Teléfono en horizontal: ecualizador y fader lado a lado, para que quepa sin deslizar
        val beside = maxHeight < 520.dp && maxWidth >= 600.dp
        val fits = maxHeight >= 520.dp || beside && maxHeight >= 220.dp
        Section("HARDWARE OUT · A1 A2 A3", if (fits) Modifier.fillMaxSize() else Modifier.verticalScroll(rememberScrollState())) {
            Row(if (fits) Modifier.weight(1f) else Modifier.height(if (beside) 240.dp else 520.dp), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                s.buses.forEach { BusStrip(link, it, beside, Modifier.weight(1f).fillMaxHeight()) }
            }
        }
    }
}

private fun db(v: Double) = "%+.1f dB".format(java.util.Locale.ROOT, v)

@Composable
private fun BusStrip(link: Link, b: Bus, beside: Boolean, modifier: Modifier) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape((t.radius * .35f).dp)
    var held by remember { mutableStateOf<String?>(null) } // lo que se está moviendo: el dedo tapa la perilla
    val gain = link.value(b.id, "gain", b.gain); val mute = link.value(b.id, "mute", b.mute)
    @Composable fun knob(p: String, label: String, min: Double, max: Double, default: Double, m: Modifier, f: (Double) -> String) =
        Knob(label, link.value(b.id, p, b.values.getValue(p)), min, max, default, f, m, { held = it }) { link.set(b.id, p, it) }

    @Composable fun Title() = Text(held ?: b.title, color = t.accent, fontSize = if (held == null) 15.sp else 12.sp, lineHeight = 20.sp, fontWeight = FontWeight.Bold, maxLines = 1)
    @Composable fun Device(m: Modifier) = Picker(b.devices, link.value(b.id, "device", b.device), m, small = true) { link.set(b.id, "device", it) }
    @Composable fun Equalizer() {
        Row {
            knob("low", "Bass", -12.0, 12.0, 0.0, Modifier.weight(1f), ::db)
            knob("mid", "Mid", -12.0, 12.0, 0.0, Modifier.weight(1f), ::db)
            knob("high", "Treble", -12.0, 12.0, 0.0, Modifier.weight(1f), ::db)
        }
        Row(Modifier.padding(top = 4.dp)) {
            knob("hpf", "HPF Hz", 20.0, 500.0, 20.0, Modifier.weight(1f)) { "${it.roundToInt()} Hz" }
            knob("lpf", "LPF kHz", 2.0, 20.0, 20.0, Modifier.weight(1f)) { "%.1f kHz".format(java.util.Locale.ROOT, it) }
        }
    }
    @Composable fun Pad(m: Modifier) = PanPad(link.value(b.id, "pan", b.values.getValue("pan")), link.value(b.id, "pad", b.values.getValue("pad")),
        m.fillMaxWidth().padding(top = 6.dp), { held = it }) { x, y -> link.set(b.id, "pan", x); link.set(b.id, "pad", y) }
    @Composable fun Fader(m: Modifier) = Row(m) {
        Meter({ link.levels[b.id] ?: 0f }, Modifier.width(9.dp).fillMaxHeight(), vertical = true)
        VFader(b.title, gain, Modifier.fillMaxHeight()) { link.set(b.id, "gain", it) }
        Spacer(Modifier.width(9.dp))
    }
    @Composable fun MuteChip() = Chip("Mute", mute, Modifier.padding(top = 6.dp), alert = true) { link.set(b.id, "mute", !mute) }

    val frame = modifier.clip(shape).background(lerp(t.bg, t.text, .09f)).border(1.dp, t.line, shape).padding(5.dp)
    if (beside) Column(frame) {
        Row(verticalAlignment = Alignment.CenterVertically) { Title(); Device(Modifier.weight(1f).padding(start = 8.dp)) }
        Warning(b.status)
        Row(Modifier.weight(1f).padding(top = 6.dp)) {
            Column(Modifier.weight(1f)) { Equalizer(); Pad(Modifier.weight(1f)) }
            Column(horizontalAlignment = Alignment.CenterHorizontally) { Fader(Modifier.weight(1f)); MuteChip() }
        }
    } else Column(frame, horizontalAlignment = Alignment.CenterHorizontally) {
        Title()
        Device(Modifier.padding(top = 3.dp))
        Warning(b.status)
        Text("EQUALIZER", Modifier.padding(top = 5.dp, bottom = 2.dp), t.dim, 9.sp)
        Equalizer()
        Pad(Modifier.height(84.dp))
        Fader(Modifier.weight(1f).padding(top = 8.dp))
        MuteChip()
    }
}

// ============================ Temas y ajustes ============================

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Themes(link: Link, s: MixerState) {
    val t = s.theme
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Section("TEMAS LISTOS") {
            Text("Cambian a la vez el PC y el celular. Los colores sueltos se eligen en el PC.", Modifier.padding(bottom = 8.dp), t.dim, 12.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                t.presets.forEachIndexed { i, p ->
                    val active = p.accent == t.accent && p.bg == t.bg
                    val shape = RoundedCornerShape((t.radius / 2).dp)
                    Column(Modifier.width(104.dp).clip(shape).background(p.bg).border(2.dp, if (active) t.accent else t.line, shape)
                        .clickable { link.set("theme", "preset", i) }.padding(8.dp)) {
                        Box(Modifier.fillMaxWidth().height(24.dp).clip(RoundedCornerShape(5.dp)).background(Brush.horizontalGradient(listOf(p.g1, p.g2))))
                        Text(p.name, Modifier.padding(top = 6.dp), p.accent, 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                    }
                }
            }
        }
        Section("EFECTOS") {
            @Composable fun effect(name: String, p: String, v: Double, max: Double, unit: String) {
                val x = link.value("theme", p, v)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(name, Modifier.width(112.dp), t.text, 13.sp)
                    HSlider(name, x, 0.0, max, Modifier.weight(1f)) { link.set("theme", p, it) }
                    Text("${x.roundToInt()}$unit", Modifier.width(52.dp), t.text, 13.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.End)
                }
            }
            if (t.canTransparency) effect("Transparencia (en el PC)", "trans", t.transparency, 80.0, " %")
            effect("Bloom", "bloom", t.bloom * 100.0, 100.0, " %")
            effect("Esquinas", "round", t.radius.toDouble(), 24.0, " px")
        }
        Section("PANEL DE APLICACIONES") {
            Text("Color de las teclas", color = t.dim, fontSize = 12.sp)
            Picker(t.keys, t.key, Modifier.padding(vertical = 4.dp)) { link.set("theme", "key", it) }
            Text("Relleno de los huecos", Modifier.padding(top = 4.dp), t.dim, 12.sp)
            Picker(t.fills, t.fill, Modifier.padding(vertical = 4.dp)) { link.set("theme", "fill", it) }
        }
    }
}

@Composable
private fun Settings(link: Link, s: MixerState) {
    val t = LocalTheme.current
    var sure by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Section("NIVEL MÁXIMO DE LAS SALIDAS") {
            Text("Lo que entrega cada salida con su fader al 100 %. En el centro, 0 dB. Doble toque: vuelve a 0 dB.", Modifier.padding(bottom = 6.dp), t.dim, 12.sp)
            s.buses.forEach { b ->
                val max = link.value(b.id, "max", b.values.getValue("max"))
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(b.title, Modifier.width(36.dp), t.accent, 14.sp, fontWeight = FontWeight.Bold)
                    // 0 dB en el centro: -40…0 a la izquierda, 0…+6 a la derecha
                    HSlider("Nivel máximo de ${b.title}", if (max <= 0) 50 * (1 + max / 40) else 50 + 50 * max / 6, 0.0, 100.0, Modifier.weight(1f), default = 50.0) {
                        link.set(b.id, "max", if (it <= 50) -40 * (1 - it / 50) else 6 * (it - 50) / 50)
                    }
                    Text(db(max), Modifier.width(72.dp), t.text, 13.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.End)
                }
            }
        }
        Section("ESTE CELULAR") {
            Text("Los botones de volumen del celular cambian el volumen general mientras la app está abierta.", color = t.text, fontSize = 13.sp)
            Row(Modifier.padding(top = 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (!sure) Chip("Olvidar este PC", false) { sure = true }
                else { Chip("Sí, olvidar", true, alert = true) { link.forget() }; Chip("Cancelar", false) { sure = false } }
            }
        }
    }
}
