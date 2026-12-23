package com.happm3.vpn.ui

import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import android.os.Build
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.core.view.WindowCompat
import com.happm3.vpn.model.AppSettings
import kotlin.math.abs
import kotlin.math.max

private fun hslColor(h: Float, s: Float, l: Float): Color = Color.hsl(
    hue = ((h % 360f) + 360f) % 360f,
    saturation = s.coerceIn(0f, 1f),
    lightness = l.coerceIn(0f, 1f)
)

fun colorToHsl(color: Color): Triple<Float, Float, Float> {
    val r = color.red
    val g = color.green
    val b = color.blue
    val max = maxOf(r, g, b)
    val min = minOf(r, g, b)
    val l = (max + min) / 2f
    val d = max - min
    if (d < 1e-6f) return Triple(0f, 0f, l)
    val s = (d / (1f - abs(2f * l - 1f))).coerceIn(0f, 1f)
    val h = when (max) {
        r -> 60f * (((g - b) / d) % 6f)
        g -> 60f * (((b - r) / d) + 2f)
        else -> 60f * (((r - g) / d) + 4f)
    }
    return Triple((h + 360f) % 360f, s, l)
}

fun seedScheme(seedColor: Int, dark: Boolean): ColorScheme {
    val (h, rawS, _) = colorToHsl(Color(seedColor))
    val s = rawS.coerceIn(0.35f, 0.9f)
    return if (dark) {
        darkColorScheme(
            primary = hslColor(h, s * 0.9f, 0.80f),
            onPrimary = hslColor(h, s, 0.16f),
            primaryContainer = hslColor(h, s * 0.85f, 0.32f),
            onPrimaryContainer = hslColor(h, s * 0.7f, 0.92f),
            inversePrimary = hslColor(h, s, 0.42f),
            secondary = hslColor(h, s * 0.35f, 0.78f),
            onSecondary = hslColor(h, s * 0.35f, 0.16f),
            secondaryContainer = hslColor(h, s * 0.35f, 0.28f),
            onSecondaryContainer = hslColor(h, s * 0.3f, 0.92f),
            tertiary = hslColor(h + 60f, s * 0.6f, 0.78f),
            onTertiary = hslColor(h + 60f, s * 0.6f, 0.16f),
            tertiaryContainer = hslColor(h + 60f, s * 0.6f, 0.30f),
            onTertiaryContainer = hslColor(h + 60f, s * 0.6f, 0.92f),
            error = Color(0xFFF2B8B5),
            onError = Color(0xFF601410),
            errorContainer = Color(0xFF8C1D18),
            onErrorContainer = Color(0xFFF9DEDC),
            background = hslColor(h, s * 0.25f, 0.075f),
            onBackground = hslColor(h, s * 0.15f, 0.90f),
            surface = hslColor(h, s * 0.25f, 0.075f),
            onSurface = hslColor(h, s * 0.15f, 0.90f),
            surfaceVariant = hslColor(h, s * 0.2f, 0.22f),
            onSurfaceVariant = hslColor(h, s * 0.15f, 0.80f),
            inverseSurface = hslColor(h, s * 0.15f, 0.90f),
            inverseOnSurface = hslColor(h, s * 0.15f, 0.16f),
            outline = hslColor(h, s * 0.15f, 0.60f),
            outlineVariant = hslColor(h, s * 0.18f, 0.30f),
            scrim = Color.Black,
            surfaceBright = hslColor(h, s * 0.2f, 0.24f),
            surfaceDim = hslColor(h, s * 0.2f, 0.055f),
            surfaceContainerLowest = hslColor(h, s * 0.2f, 0.045f),
            surfaceContainerLow = hslColor(h, s * 0.2f, 0.10f),
            surfaceContainer = hslColor(h, s * 0.2f, 0.125f),
            surfaceContainerHigh = hslColor(h, s * 0.2f, 0.165f),
            surfaceContainerHighest = hslColor(h, s * 0.2f, 0.22f)
        )
    } else {
        lightColorScheme(
            primary = hslColor(h, s, 0.42f),
            onPrimary = Color.White,
            primaryContainer = hslColor(h, s * 0.9f, 0.90f),
            onPrimaryContainer = hslColor(h, s, 0.13f),
            inversePrimary = hslColor(h, s * 0.9f, 0.80f),
            secondary = hslColor(h, s * 0.35f, 0.40f),
            onSecondary = Color.White,
            secondaryContainer = hslColor(h, s * 0.35f, 0.90f),
            onSecondaryContainer = hslColor(h, s * 0.35f, 0.13f),
            tertiary = hslColor(h + 60f, s * 0.6f, 0.40f),
            onTertiary = Color.White,
            tertiaryContainer = hslColor(h + 60f, s * 0.6f, 0.90f),
            onTertiaryContainer = hslColor(h + 60f, s * 0.6f, 0.13f),
            error = Color(0xFFB3261E),
            onError = Color.White,
            errorContainer = Color(0xFFF9DEDC),
            onErrorContainer = Color(0xFF410E0B),
            background = hslColor(h, s * 0.25f, 0.985f),
            onBackground = hslColor(h, s * 0.15f, 0.11f),
            surface = hslColor(h, s * 0.25f, 0.985f),
            onSurface = hslColor(h, s * 0.15f, 0.11f),
            surfaceVariant = hslColor(h, s * 0.25f, 0.90f),
            onSurfaceVariant = hslColor(h, s * 0.15f, 0.30f),
            inverseSurface = hslColor(h, s * 0.15f, 0.20f),
            inverseOnSurface = hslColor(h, s * 0.15f, 0.95f),
            outline = hslColor(h, s * 0.15f, 0.50f),
            outlineVariant = hslColor(h, s * 0.18f, 0.80f),
            scrim = Color.Black,
            surfaceBright = hslColor(h, s * 0.2f, 0.985f),
            surfaceDim = hslColor(h, s * 0.2f, 0.87f),
            surfaceContainerLowest = hslColor(h, s * 0.2f, 1.0f),
            surfaceContainerLow = hslColor(h, s * 0.2f, 0.96f),
            surfaceContainer = hslColor(h, s * 0.2f, 0.94f),
            surfaceContainerHigh = hslColor(h, s * 0.2f, 0.92f),
            surfaceContainerHighest = hslColor(h, s * 0.2f, 0.90f)
        )
    }
}

val LocalLiquidGlass = staticCompositionLocalOf { true }

@Composable
fun LiquidGlassBackdrop(modifier: Modifier = Modifier) {
    val scheme = MaterialTheme.colorScheme
    val dark = scheme.background.luminance() < 0.5f
    val base = Brush.linearGradient(
        colors = listOf(
            scheme.background,
            if (dark) scheme.surfaceContainerLow else scheme.surfaceContainer
        ),
        start = Offset.Zero,
        end = Offset(Float.POSITIVE_INFINITY, Float.POSITIVE_INFINITY)
    )
    Canvas(modifier.fillMaxSize()) {
        drawRect(brush = base)
        val maxDim = max(size.width, size.height)
        val radius = maxDim * 0.64f
        val primaryCenter = Offset(size.width * 0.10f, size.height * 0.14f)
        drawCircle(
            brush = Brush.radialGradient(
                colors = listOf(
                    scheme.primary.copy(alpha = if (dark) 0.50f else 0.38f),
                    Color.Transparent
                ),
                center = primaryCenter,
                radius = radius
            ),
            radius = radius,
            center = primaryCenter
        )
        val tertiaryCenter = Offset(size.width * 0.94f, size.height * 0.80f)
        drawCircle(
            brush = Brush.radialGradient(
                colors = listOf(
                    scheme.tertiary.copy(alpha = if (dark) 0.42f else 0.30f),
                    Color.Transparent
                ),
                center = tertiaryCenter,
                radius = radius * 0.92f
            ),
            radius = radius * 0.92f,
            center = tertiaryCenter
        )
        val secondaryCenter = Offset(size.width * 0.88f, size.height * 0.16f)
        drawCircle(
            brush = Brush.radialGradient(
                colors = listOf(
                    scheme.secondary.copy(alpha = if (dark) 0.30f else 0.24f),
                    Color.Transparent
                ),
                center = secondaryCenter,
                radius = radius * 0.74f
            ),
            radius = radius * 0.74f,
            center = secondaryCenter
        )
        val glowCenter = Offset(size.width * 0.22f, size.height * 0.90f)
        drawCircle(
            brush = Brush.radialGradient(
                colors = listOf(
                    scheme.primaryContainer.copy(alpha = if (dark) 0.32f else 0.28f),
                    Color.Transparent
                ),
                center = glowCenter,
                radius = radius * 0.68f
            ),
            radius = radius * 0.68f,
            center = glowCenter
        )
    }
}

@Composable
fun HappTheme(settings: AppSettings, content: @Composable () -> Unit) {
    val dark = when (settings.themeMode) {
        "light" -> false
        "dark" -> true
        else -> isSystemInDarkTheme()
    }
    val context = LocalContext.current
    val colorScheme = remember(dark, settings.dynamicColor, settings.seedColor, context) {
        when {
            settings.dynamicColor && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S ->
                if (dark) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
            else -> seedScheme(settings.seedColor, dark)
        }
    }
    val view = LocalView.current
    if (!view.isInEditMode) {
        SideEffect {
            val activity = context.findActivity()
            if (activity != null) {
                val controller = WindowCompat.getInsetsController(activity.window, view)
                controller.isAppearanceLightStatusBars = !dark
                controller.isAppearanceLightNavigationBars = !dark
            }
        }
    }
    CompositionLocalProvider(LocalLiquidGlass provides settings.liquidGlass) {
        MaterialTheme(colorScheme = colorScheme, content = content)
    }
}

private tailrec fun Context.findActivity(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.findActivity()
    else -> null
}
