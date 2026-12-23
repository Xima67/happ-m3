package com.happm3.vpn.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.drawOutline
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

@Composable
fun GlassSurface(
    modifier: Modifier = Modifier,
    shape: Shape = RoundedCornerShape(28.dp),
    color: Color = MaterialTheme.colorScheme.surfaceContainerLow,
    contentColor: Color = Color.Unspecified,
    elevation: Dp = 0.dp,
    accentBorder: Color? = null,
    enabled: Boolean = true,
    onClick: (() -> Unit)? = null,
    content: @Composable BoxScope.() -> Unit
) {
    val glass = LocalLiquidGlass.current
    val scheme = MaterialTheme.colorScheme
    val dark = scheme.background.luminance() < 0.5f
    val resolvedContent = when {
        contentColor != Color.Unspecified -> contentColor
        color == scheme.primary -> scheme.onPrimary
        color == scheme.primaryContainer -> scheme.onPrimaryContainer
        color == scheme.secondary -> scheme.onSecondary
        color == scheme.secondaryContainer -> scheme.onSecondaryContainer
        color == scheme.tertiary -> scheme.onTertiary
        color == scheme.tertiaryContainer -> scheme.onTertiaryContainer
        color == scheme.error -> scheme.onError
        color == scheme.errorContainer -> scheme.onErrorContainer
        color == scheme.surfaceVariant -> scheme.onSurfaceVariant
        color == scheme.background -> scheme.onBackground
        else -> scheme.onSurface
    }
    val fill = if (glass) color.copy(alpha = if (dark) 0.46f else 0.54f) else color
    val shadowTint = if (dark) Color.Black else scheme.primary.copy(alpha = 0.35f)

    val glassOverlay = Modifier.drawWithCache {
        val outline = shape.createOutline(size, layoutDirection, this)
        val corner = Offset(size.width, size.height)
        val bright = Color.White.copy(alpha = if (dark) 0.52f else 0.90f)
        val soft = Color.White.copy(alpha = if (dark) 0.14f else 0.32f)
        val dim = Color.White.copy(alpha = if (dark) 0.04f else 0.10f)
        val specularBrush = Brush.linearGradient(
            colors = listOf(bright, soft, dim, soft, bright.copy(alpha = bright.alpha * 0.6f)),
            start = Offset.Zero,
            end = corner
        )
        val specularStroke = Stroke(width = 1.2.dp.toPx())
        val accentStroke = Stroke(width = (if (glass) 1.7.dp else 1.5.dp).toPx())
        val glowBrush = Brush.radialGradient(
            colors = listOf(
                Color.White.copy(alpha = if (dark) 0.12f else 0.20f),
                Color.Transparent
            ),
            center = Offset(size.width * 0.18f, 0f),
            radius = maxOf(size.width, size.height) * 0.9f
        )
        val sheenBrush = Brush.verticalGradient(
            colors = listOf(
                Color.White.copy(alpha = if (dark) 0.14f else 0.30f),
                Color.White.copy(alpha = if (dark) 0.03f else 0.08f),
                Color.Transparent
            ),
            startY = 0f,
            endY = size.height * 0.75f
        )
        onDrawBehind {
            if (glass) {
                drawRect(brush = glowBrush)
                drawRect(brush = sheenBrush)
                drawOutline(outline = outline, brush = specularBrush, style = specularStroke)
            }
            if (accentBorder != null) {
                drawOutline(outline = outline, color = accentBorder, style = accentStroke)
            }
        }
    }

    val baseModifier = modifier
        .then(
            if (glass && elevation > 0.dp) {
                Modifier.shadow(
                    elevation = elevation,
                    shape = shape,
                    clip = false,
                    ambientColor = shadowTint,
                    spotColor = shadowTint
                )
            } else {
                Modifier
            }
        )
        .clip(shape)
        .background(fill)
        .then(glassOverlay)
        .then(
            if (onClick != null) {
                Modifier.clickable(enabled = enabled, onClick = onClick)
            } else {
                Modifier
            }
        )

    CompositionLocalProvider(LocalContentColor provides resolvedContent) {
        Box(modifier = baseModifier, content = content)
    }
}
