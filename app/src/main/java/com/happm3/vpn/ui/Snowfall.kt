package com.happm3.vpn.ui

import androidx.compose.foundation.Canvas
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.unit.dp
import kotlin.math.sin
import kotlin.random.Random

private class Snowflake(
    val x: Float,
    val startY: Float,
    val radiusDp: Float,
    val speed: Float,
    val sway: Float,
    val phase: Float,
    val drift: Float,
    val alpha: Float
)

@Composable
fun SnowfallBackground(
    modifier: Modifier = Modifier,
    flakeCount: Int = 110
) {
    val scheme = MaterialTheme.colorScheme
    val dark = scheme.background.luminance() < 0.5f
    val flakes = remember(flakeCount) {
        val random = Random(20261231)
        List(flakeCount) {
            val depth = random.nextFloat()
            Snowflake(
                x = random.nextFloat(),
                startY = random.nextFloat(),
                radiusDp = 0.9f + depth * 2.6f,
                speed = 0.025f + depth * 0.055f,
                sway = 0.6f + random.nextFloat() * 1.4f,
                phase = random.nextFloat() * 6.2831853f,
                drift = (random.nextFloat() - 0.5f) * 28f,
                alpha = 0.35f + depth * 0.5f
            )
        }
    }
    var time by remember { mutableFloatStateOf(0f) }
    LaunchedEffect(Unit) {
        var last = 0L
        while (true) {
            withFrameNanos { now ->
                if (last != 0L) {
                    val dt = ((now - last) / 1_000_000_000f).coerceIn(0f, 0.1f)
                    time += dt
                }
                last = now
            }
        }
    }
    Canvas(modifier = modifier) {
        val width = size.width
        val height = size.height
        if (width <= 0f || height <= 0f) return@Canvas
        val t = time
        val margin = 24f
        val span = height + margin * 2f
        val flakeColor = if (dark) Color.White else Color(0xFF5F8FBF)
        val coreColor = if (dark) Color.White else Color.White

        flakes.forEach { flake ->
            val y = ((flake.startY * span + flake.speed * height * t) % span + span) % span - margin
            val swayOffset = sin(t * flake.sway + flake.phase) * 26f
            val x = ((flake.x * width + swayOffset + flake.drift * t) % width + width) % width
            val radius = flake.radiusDp.dp.toPx()
            drawCircle(
                color = flakeColor.copy(alpha = flake.alpha * 0.75f),
                radius = radius,
                center = Offset(x, y)
            )
            if (!dark) {
                drawCircle(
                    color = coreColor.copy(alpha = flake.alpha * 0.9f),
                    radius = radius * 0.55f,
                    center = Offset(x, y)
                )
            }
        }
    }
}
