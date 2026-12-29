package com.crhissjmc.minimixer

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipRect
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin

val LocalTheme = compositionLocalOf { ThemeState() }
val MuteRed = Color(0xFFD04848)
private val Yellow = Color(0xFFE8C23C)
private val Red = Color(0xFFE04A4A)

/** Resplandor con trazos concéntricos, igual que el panel de apps del PC. */
fun Modifier.glow(color: Color, strength: Float, radius: Dp) = if (strength < .01f) this else drawBehind {
    for (i in 7 downTo 1) drawRoundRect(color.copy(alpha = strength * .16f), cornerRadius = CornerRadius(radius.toPx()), style = Stroke(i * 2.6f * density))
}

/** Accesibilidad: TalkBack lo lee y lo mueve como un deslizador. */
private fun Modifier.adjustable(label: String, value: Double, min: Double, max: Double, onChange: (Double) -> Unit) = semantics {
    contentDescription = label
    progressBarRangeInfo = ProgressBarRangeInfo(value.toFloat(), min.toFloat()..max.toFloat())
    setProgress { onChange(it.toDouble().coerceIn(min, max)); true }
}

@Composable
fun Knob(label: String, value: Double, min: Double, max: Double, default: Double, format: (Double) -> String,
         modifier: Modifier, onHold: (String?) -> Unit, onChange: (Double) -> Unit) {
    val t = LocalTheme.current
    val measurer = rememberTextMeasurer()
    val current by rememberUpdatedState(value)
    val change by rememberUpdatedState(onChange)
    val hold by rememberUpdatedState(onHold)
    fun show(v: Double) = hold("$label ${format(v)}")
    Canvas(modifier.height(54.dp).adjustable(label, value, min, max, onChange)
        .pointerInput(min, max) { detectTapGestures(onDoubleTap = { change(default) }) }
        .pointerInput(min, max) {
            var v = 0.0
            detectVerticalDragGestures(onDragStart = { v = current; show(v) }, onDragEnd = { hold(null) }, onDragCancel = { hold(null) }) { e, dy ->
                e.consume()
                v = (v - dy / (190 * density) * (max - min)).coerceIn(min, max)
                change(v); show(v)
            }
        }) {
        val r = (minOf(size.width, size.height - 14.dp.toPx()) / 2 - 2.dp.toPx())
        val c = Offset(size.width / 2, r + 2.dp.toPx())
        drawCircle(lerp(t.bg, t.text, .12f), r, c)
        drawCircle(lerp(t.bg, t.text, .62f), r, c, style = Stroke(1.5.dp.toPx()))
        val range = max - min
        val angle = -135 + (value - min) / range * 270
        val from = if (min < 0 && max > 0) -135 + -min / range * 270 else -135.0
        drawArc(t.accent, (minOf(from, angle) - 90).toFloat(), kotlin.math.abs(angle - from).toFloat(), false,
            Offset(c.x - r, c.y - r), Size(r * 2, r * 2), style = Stroke(2.5.dp.toPx(), cap = StrokeCap.Round))
        val a = Math.toRadians(angle)
        val d = r - 5.dp.toPx()
        drawCircle(t.text, 2.dp.toPx(), Offset(c.x + d * sin(a).toFloat(), c.y - d * cos(a).toFloat()))
        val number = measurer.measure(if (max > 100) value.roundToInt().toString() else "%.1f".format(java.util.Locale.ROOT, value).removeSuffix(".0"),
            TextStyle(t.text, 9.sp), maxLines = 1)
        drawText(number, topLeft = Offset(c.x - number.size.width / 2, c.y - number.size.height * .35f))
        val name = measurer.measure(label, TextStyle(t.dim, 9.sp), maxLines = 1, softWrap = false)
        drawText(name, topLeft = Offset(c.x - name.size.width / 2, size.height - name.size.height))
    }
}

@Composable
fun PanPad(x: Double, y: Double, modifier: Modifier, onHold: (String?) -> Unit, onChange: (Double, Double) -> Unit) {
    val t = LocalTheme.current
    val measurer = rememberTextMeasurer()
    val now by rememberUpdatedState(x to y)
    val change by rememberUpdatedState(onChange)
    val hold by rememberUpdatedState(onHold)
    Canvas(modifier.semantics { contentDescription = "Paneo y brillo" }
        .pointerInput(Unit) { detectTapGestures(onDoubleTap = { change(0.0, 0.0) }) }
        .pointerInput(Unit) {
            var px = 0.0; var py = 0.0
            detectDragGestures(onDragStart = { px = now.first; py = now.second }, onDragEnd = { hold(null) }, onDragCancel = { hold(null) }) { e, d ->
                e.consume()
                px = (px + d.x / size.width * 2).coerceIn(-1.0, 1.0)
                py = (py - d.y / size.height * 2).coerceIn(-1.0, 1.0)
                change(px, py)
                hold((if (kotlin.math.abs(px) < .02) "centro" else (if (px < 0) "L " else "R ") + (kotlin.math.abs(px) * 100).roundToInt()) + " · " + (py * 100).roundToInt() + "%")
            }
        }) {
        val corner = CornerRadius(4.dp.toPx())
        val inset = 9.dp.toPx()
        drawRoundRect(lerp(t.bg, t.text, .02f), cornerRadius = corner)
        drawRoundRect(t.line, cornerRadius = corner, style = Stroke(1.dp.toPx()))
        val grid = lerp(t.bg, t.text, .12f)
        drawLine(grid, Offset(size.width / 2, inset), Offset(size.width / 2, size.height - inset))
        drawLine(grid, Offset(inset, size.height / 2), Offset(size.width - inset, size.height / 2))
        fun text(s: String, place: (Float, Float) -> Offset) {
            val m = measurer.measure(s, TextStyle(t.dim, 8.sp)); drawText(m, topLeft = place(m.size.width.toFloat(), m.size.height.toFloat()))
        }
        val m = 3.dp.toPx()
        text("brillo +") { w, _ -> Offset(size.width / 2 - w / 2, 1f) }
        text("brillo −") { w, h -> Offset(size.width / 2 - w / 2, size.height - h - 1) }
        text("L") { _, h -> Offset(m, size.height / 2 - h / 2) }
        text("R") { w, h -> Offset(size.width - w - m, size.height / 2 - h / 2) }
        val h = 14.dp.toPx()
        val at = Offset(inset + ((x + 1) / 2).toFloat() * (size.width - 2 * inset) - h / 2, inset + (1 - (y + 1) / 2).toFloat() * (size.height - 2 * inset) - h / 2)
        drawRoundRect(t.dim, at, Size(h, h), CornerRadius(2.dp.toPx()))
        drawRoundRect(t.accent, at, Size(h, h), CornerRadius(2.dp.toPx()), style = Stroke(1.5.dp.toPx()))
    }
}

/** Fader vertical de A1/A2/A3: columna del color del tema con el % en el tirador. */
@Composable
fun VFader(label: String, value: Double, modifier: Modifier, onChange: (Double) -> Unit) {
    val t = LocalTheme.current
    val measurer = rememberTextMeasurer()
    val current by rememberUpdatedState(value)
    val change by rememberUpdatedState(onChange)
    Canvas(modifier.width(50.dp).adjustable("Volumen de $label", value, 0.0, 100.0, onChange)
        .pointerInput(Unit) {
            var v = 0.0
            detectVerticalDragGestures(onDragStart = { v = current }) { e, dy ->
                e.consume()
                v = (v - dy / (size.height - 42 * density) * 100).coerceIn(0.0, 100.0)
                change(v)
            }
        }) {
        val w = 28.dp.toPx(); val knob = 20.dp.toPx(); val cx = size.width / 2
        val y = knob + (1 - value / 100).toFloat() * (size.height - 2 * knob)
        val corner = CornerRadius(w / 2)
        val track = Offset(cx - w / 2, 0f)
        for (i in 6 downTo 1) if (t.bloom > .01f)
            drawRoundRect(t.accent.copy(alpha = t.bloom * .1f), Offset(track.x, y), Size(w, size.height - y), corner, style = Stroke(i * 2.6f * density))
        drawRoundRect(lerp(t.bg, t.text, .02f), track, Size(w, size.height), corner)
        clipRect(top = y) {
            val g = 4.dp.toPx()
            drawRoundRect(t.accent, Offset(track.x + g, g), Size(w - 2 * g, size.height - 2 * g), CornerRadius(w / 2 - g))
        }
        val gain = measurer.measure("Fader Gain", TextStyle(if (t.accent.luminance() > .15f) lerp(t.accent, Color.Black, .6f) else lerp(t.accent, Color.White, .6f), 11.sp, FontWeight.SemiBold))
        rotate(-90f, Offset(cx, size.height)) {
            drawText(gain, topLeft = Offset(cx + 14.dp.toPx(), size.height - gain.size.height / 2))
        }
        drawRoundRect(t.accent, track, Size(w, size.height), corner, style = Stroke(2.dp.toPx()))
        drawCircle(lerp(Color(0xFF20262C), t.accent, .38f), knob, Offset(cx, y))
        drawCircle(lerp(t.accent, Color.White, .35f), knob, Offset(cx, y), style = Stroke(2.dp.toPx()))
        val text = measurer.measure("${value.roundToInt()}%", TextStyle(Color.White, 11.sp, FontWeight.Bold))
        drawText(text, topLeft = Offset(cx - text.size.width / 2, y - text.size.height / 2))
    }
}

/** Barra horizontal. Arrastre relativo: tocarla no hace saltar el volumen. [onStrip] = blanca, sobre la franja de color. */
@Composable
fun HSlider(label: String, value: Double, min: Double, max: Double, modifier: Modifier = Modifier,
            onStrip: Boolean = false, default: Double? = null, onChange: (Double) -> Unit) {
    val t = LocalTheme.current
    val current by rememberUpdatedState(value)
    val change by rememberUpdatedState(onChange)
    Canvas(modifier.height(40.dp).adjustable(label, value, min, max, onChange)
        .pointerInput(default) { if (default != null) detectTapGestures(onDoubleTap = { change(default) }) }
        .pointerInput(min, max) {
            var v = 0.0
            detectHorizontalDragGestures(onDragStart = { v = current }) { e, dx ->
                e.consume()
                v = (v + dx / (size.width - 20 * density) * (max - min)).coerceIn(min, max)
                change(v)
            }
        }) {
        val h = 6.dp.toPx(); val cy = size.height / 2; val r = 10.dp.toPx()
        val x = r + ((value - min) / (max - min)).toFloat() * (size.width - 2 * r)
        val corner = CornerRadius(h / 2)
        drawRoundRect(if (onStrip) Color.White.copy(alpha = .31f) else lerp(t.bg, t.text, .16f), Offset(0f, cy - h / 2), Size(size.width, h), corner)
        if (!onStrip && t.bloom > .01f) for (i in 5 downTo 1)
            drawRoundRect(t.accent.copy(alpha = t.bloom * .12f), Offset(0f, cy - h / 2), Size(x, h), corner, style = Stroke(i * 2.6f * density))
        drawRoundRect(if (onStrip) Color.White else t.accent, Offset(0f, cy - h / 2), Size(x, h), corner)
        if (onStrip) drawRoundRect(Color.White, Offset(x - 4.dp.toPx(), cy - 11.dp.toPx()), Size(8.dp.toPx(), 22.dp.toPx()), CornerRadius(3.dp.toPx()))
        else {
            drawCircle(Color.White, r * .85f, Offset(x, cy))
            drawCircle(t.accent, r * .85f, Offset(x, cy), style = Stroke(2.dp.toPx()))
        }
    }
}

/** Medidor -60..0 dBFS. El nivel se lee al dibujar: refrescarlo no recompone la pantalla. */
@Composable
fun Meter(level: () -> Float, modifier: Modifier, vertical: Boolean = false, plain: Boolean = false) {
    val t = LocalTheme.current
    Canvas(modifier) {
        val f = level().coerceIn(0f, 1f)
        if (plain) {
            val corner = CornerRadius(size.height / 2)
            drawRoundRect(Color.White.copy(alpha = .22f), cornerRadius = corner)
            if (f > 0) drawRoundRect(Color.White, size = Size(size.width * f, size.height), cornerRadius = corner)
            return@Canvas
        }
        drawRect(lerp(t.bg, t.text, if (t.light) .10f else .06f))
        val stops = arrayOf(0f to lerp(t.accent, Color.Black, .25f), .79f to t.accent, .80f to Yellow, .94f to Yellow, .95f to Red, 1f to Red)
        val step = 4.dp.toPx()
        val back = lerp(t.bg, if (t.light) t.text else Color.Black, .22f)
        if (vertical) {
            clipRect(top = size.height * (1 - f)) { drawRect(Brush.verticalGradient(*stops, startY = size.height, endY = 0f)) }
            var y = 0f; while (y < size.height) { drawLine(back, Offset(0f, y), Offset(size.width, y), 1.dp.toPx()); y += step }
        } else {
            clipRect(right = size.width * f) { drawRect(Brush.horizontalGradient(*stops)) }
            var x = 0f; while (x < size.width) { drawLine(back, Offset(x, 0f), Offset(x, size.height), 1.dp.toPx()); x += step }
        }
    }
}

fun DrawScope.speaker(color: Color, muted: Boolean) {
    val u = size.minDimension / 24
    fun p(x: Float, y: Float) = Offset(x * u, y * u)
    val body = Path().apply { moveTo(4 * u, 9 * u); lineTo(4 * u, 15 * u); lineTo(8 * u, 15 * u); lineTo(13 * u, 19 * u); lineTo(13 * u, 5 * u); lineTo(8 * u, 9 * u); close() }
    val s = Stroke(1.9f * u, cap = StrokeCap.Round)
    drawPath(body, color, style = s)
    if (muted) {
        drawLine(color, p(17f, 9.5f), p(22f, 14.5f), 1.9f * u, StrokeCap.Round); drawLine(color, p(22f, 9.5f), p(17f, 14.5f), 1.9f * u, StrokeCap.Round)
    } else {
        drawArc(color, -45f, 90f, false, p(11f, 7f), Size(10 * u, 10 * u), style = s)
        drawArc(color, -45f, 90f, false, p(8.5f, 4f), Size(15 * u, 16 * u), style = s)
    }
}

@Composable
fun SpeakerButton(muted: Boolean, tint: Color, size: Dp, icon: Dp, modifier: Modifier = Modifier, onClick: () -> Unit) {
    Box(modifier.size(size).clickable(role = Role.Switch, onClickLabel = if (muted) "Quitar silencio" else "Silenciar", onClick = onClick), Alignment.Center) {
        Box(Modifier.clip(RoundedCornerShape(5.dp)).background(if (muted) MuteRed else Color.Transparent).padding(3.dp)) {
            Canvas(Modifier.size(icon).semantics { contentDescription = if (muted) "Silenciado" else "Con sonido" }) { speaker(if (muted) Color.White else tint, muted) }
        }
    }
}

@Composable
fun Chip(text: String, on: Boolean, modifier: Modifier = Modifier, onStrip: Boolean = false, alert: Boolean = false, onClick: () -> Unit) {
    val t = LocalTheme.current
    val shape = RoundedCornerShape(7.dp)
    val accent = if (alert) MuteRed else t.accent
    val back = when { !on -> Color.Transparent; onStrip -> Color.White; alert -> MuteRed; else -> lerp(t.bg, accent, .22f) }
    val ink = when { onStrip -> if (on) Color(0xFF1B2230) else Color.White; on && alert -> Color.White; on -> accent; else -> t.dim }
    Box(modifier.clip(shape).background(back).border(1.dp, if (onStrip) Color.White.copy(alpha = .55f) else if (on) accent else t.line, shape)
        .clickable(role = Role.Switch, onClick = onClick).padding(horizontal = 12.dp, vertical = 10.dp), Alignment.Center) {
        Text(text, color = ink, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

@Composable
fun Picker(options: List<String>, selected: Int, modifier: Modifier = Modifier, small: Boolean = false, onPick: (Int) -> Unit) {
    val t = LocalTheme.current
    var open by remember { mutableStateOf(false) }
    val shape = RoundedCornerShape(5.dp)
    Box(modifier) {
        Row(Modifier.fillMaxWidth().clip(shape).background(lerp(t.bg, t.text, .02f)).border(1.dp, t.line, shape).clickable { open = true }
            .padding(horizontal = 8.dp, vertical = 11.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(options.getOrElse(selected) { "—" }, Modifier.weight(1f), t.text, if (small) 10.sp else 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text("⌄", color = t.dim, fontSize = if (small) 10.sp else 13.sp)
        }
        DropdownMenu(open, { open = false }, scrollState = rememberScrollState(), containerColor = t.panel) {
            options.forEachIndexed { i, o ->
                DropdownMenuItem({ Text(o, color = if (i == selected) t.accent else t.text, fontSize = 14.sp) }, { open = false; onPick(i) })
            }
        }
    }
}

fun Color.luminance(): Float {
    fun lin(v: Float) = if (v <= .04045f) v / 12.92f else Math.pow(((v + .055f) / 1.055f).toDouble(), 2.4).toFloat()
    return .2126f * lin(red) + .7152f * lin(green) + .0722f * lin(blue)
}
