package com.happm3.vpn.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.ArrowDownward
import androidx.compose.material.icons.rounded.ArrowUpward
import androidx.compose.material.icons.rounded.Dns
import androidx.compose.material.icons.rounded.ErrorOutline
import androidx.compose.material.icons.rounded.KeyboardArrowRight
import androidx.compose.material.icons.rounded.PowerSettingsNew
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.happm3.vpn.model.Profile
import com.happm3.vpn.util.Format
import com.happm3.vpn.vpn.TrafficStats
import com.happm3.vpn.vpn.VpnStatus
import com.happm3.vpn.vpn.VpnUiState
import kotlinx.coroutines.delay

@Composable
fun HomeScreen(
    selected: Profile?,
    vpnState: VpnUiState,
    traffic: State<TrafficStats>,
    onConnect: () -> Unit,
    onDisconnect: () -> Unit,
    onOpenServers: () -> Unit,
    modifier: Modifier = Modifier
) {
    val status = vpnState.status
    val connected = status == VpnStatus.CONNECTED
    val transitional = status == VpnStatus.CONNECTING || status == VpnStatus.DISCONNECTING
    val scheme = MaterialTheme.colorScheme
    val buttonEnabled = !transitional && (connected || selected != null)

    Box(modifier = modifier.fillMaxSize()) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 20.dp)
                .padding(top = 12.dp, bottom = 232.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            Spacer(Modifier.height(8.dp))

            val chipColor = when (status) {
                VpnStatus.CONNECTED -> scheme.primaryContainer
                VpnStatus.CONNECTING, VpnStatus.DISCONNECTING -> scheme.tertiaryContainer
                else -> scheme.surfaceContainerHigh
            }
            val chipContent = when (status) {
                VpnStatus.CONNECTED -> scheme.onPrimaryContainer
                VpnStatus.CONNECTING, VpnStatus.DISCONNECTING -> scheme.onTertiaryContainer
                else -> scheme.onSurfaceVariant
            }
            GlassSurface(
                shape = RoundedCornerShape(50),
                color = chipColor,
                contentColor = chipContent,
                elevation = 4.dp
            ) {
                Row(
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 7.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        Modifier
                            .size(8.dp)
                            .clip(CircleShape)
                            .background(
                                when (status) {
                                    VpnStatus.CONNECTED -> Color(0xFF22C55E)
                                    VpnStatus.CONNECTING, VpnStatus.DISCONNECTING -> Color(0xFFF59E0B)
                                    else -> scheme.outline
                                }
                            )
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(
                        text = when (status) {
                            VpnStatus.CONNECTED -> "Подключено"
                            VpnStatus.CONNECTING -> "Подключение…"
                            VpnStatus.DISCONNECTING -> "Отключение…"
                            else -> "Не подключено"
                        },
                        style = MaterialTheme.typography.labelLarge
                    )
                }
            }

            Spacer(Modifier.height(22.dp))

            GlassSurface(
                onClick = onOpenServers,
                modifier = Modifier.fillMaxWidth(),
                shape = RoundedCornerShape(28.dp),
                color = scheme.surfaceContainerLow,
                contentColor = scheme.onSurface,
                elevation = 6.dp
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth().padding(16.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(44.dp)
                            .clip(CircleShape)
                            .background(scheme.secondaryContainer),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            Icons.Rounded.Dns,
                            contentDescription = null,
                            modifier = Modifier.size(22.dp),
                            tint = scheme.onSecondaryContainer
                        )
                    }
                    Spacer(Modifier.width(14.dp))
                    Column(Modifier.weight(1f)) {
                        Text(
                            text = selected?.name ?: "Сервер не выбран",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        Spacer(Modifier.height(2.dp))
                        Text(
                            text = if (selected != null) {
                                "${selected.protocol.uppercase()} · ${selected.address}:${selected.port}"
                            } else {
                                "Нажмите, чтобы добавить сервер"
                            },
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    Icon(
                        Icons.Rounded.KeyboardArrowRight,
                        contentDescription = null,
                        tint = scheme.onSurfaceVariant
                    )
                }
            }

            Spacer(Modifier.height(12.dp))

            TrafficTiles(
                traffic = traffic,
                modifier = Modifier.fillMaxWidth()
            )

            val error = vpnState.error
            if (!error.isNullOrBlank()) {
                Spacer(Modifier.height(12.dp))
                GlassSurface(
                    modifier = Modifier.fillMaxWidth(),
                    shape = RoundedCornerShape(24.dp),
                    color = scheme.errorContainer,
                    contentColor = scheme.onErrorContainer,
                    elevation = 4.dp
                ) {
                    Row(
                        modifier = Modifier.padding(14.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(Icons.Rounded.ErrorOutline, contentDescription = null)
                        Spacer(Modifier.width(10.dp))
                        Column(Modifier.weight(1f)) {
                            Text(
                                "Ошибка подключения",
                                style = MaterialTheme.typography.labelLarge,
                                fontWeight = FontWeight.SemiBold
                            )
                            Text(error, style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
            }

            Spacer(Modifier.height(18.dp))
            Text(
                text = "Xray core · VLESS / VMess / Trojan / Shadowsocks",
                style = MaterialTheme.typography.labelSmall,
                color = scheme.onSurfaceVariant
            )
            Spacer(Modifier.height(16.dp))
        }

        Column(
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .fillMaxWidth()
                .padding(horizontal = 24.dp)
                .padding(top = 8.dp, bottom = 12.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            GlassSurface(
                shape = RoundedCornerShape(50),
                color = scheme.surfaceContainerHigh,
                contentColor = scheme.onSurface,
                elevation = 6.dp
            ) {
                Row(
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (connected) {
                        Box(
                            Modifier
                                .size(8.dp)
                                .clip(CircleShape)
                                .background(Color(0xFF22C55E))
                        )
                        Spacer(Modifier.width(8.dp))
                        Text(
                            text = "Подключено",
                            style = MaterialTheme.typography.labelLarge,
                            color = scheme.onSurface
                        )
                        Spacer(Modifier.width(8.dp))
                        ConnectionDuration(
                            connectedAt = vpnState.connectedAt,
                            color = scheme.primary
                        )
                    } else {
                        Text(
                            text = when {
                                transitional -> "Пожалуйста, подождите"
                                selected == null -> "Добавьте сервер, чтобы начать"
                                else -> "Нажмите, чтобы подключиться"
                            },
                            style = MaterialTheme.typography.labelLarge
                        )
                    }
                }
            }

            Spacer(Modifier.height(10.dp))

            val coreBrush = if (connected) {
                Brush.linearGradient(listOf(scheme.primary, scheme.tertiary))
            } else {
                Brush.linearGradient(listOf(scheme.primaryContainer, scheme.surfaceContainerHighest))
            }
            val coreContent = if (connected) scheme.onPrimary else scheme.primary
            val coreAlpha = if (!buttonEnabled && !transitional) 0.55f else 1f
            GlassSurface(
                shape = CircleShape,
                color = if (connected) scheme.primaryContainer else scheme.surfaceContainerHigh,
                contentColor = if (connected) scheme.onPrimaryContainer else scheme.primary,
                elevation = 18.dp,
                enabled = buttonEnabled,
                onClick = { if (connected) onDisconnect() else onConnect() }
            ) {
                Box(
                    modifier = Modifier.size(156.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Box(
                        modifier = Modifier
                            .size(118.dp)
                            .alpha(coreAlpha)
                            .clip(CircleShape)
                            .background(coreBrush)
                            .border(1.dp, Color.White.copy(alpha = 0.38f), CircleShape),
                        contentAlignment = Alignment.Center
                    ) {
                        if (transitional) {
                            CircularProgressIndicator(
                                color = coreContent,
                                strokeWidth = 5.dp,
                                modifier = Modifier.size(54.dp)
                            )
                        } else {
                            Icon(
                                imageVector = Icons.Rounded.PowerSettingsNew,
                                contentDescription = if (connected) "Отключить" else "Подключить",
                                modifier = Modifier.size(64.dp),
                                tint = coreContent
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun ConnectionDuration(
    connectedAt: Long,
    color: Color,
    modifier: Modifier = Modifier
) {
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(connectedAt) {
        while (true) {
            now = System.currentTimeMillis()
            delay(1000)
        }
    }
    val duration = if (connectedAt > 0) (now - connectedAt).coerceAtLeast(0L) else 0L
    Text(
        text = Format.formatDuration(duration),
        style = MaterialTheme.typography.labelLarge,
        fontWeight = FontWeight.SemiBold,
        color = color,
        modifier = modifier
    )
}

@Composable
private fun TrafficTiles(
    traffic: State<TrafficStats>,
    modifier: Modifier = Modifier
) {
    val stats by traffic
    Row(
        modifier = modifier,
        horizontalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        StatTile(
            icon = Icons.Rounded.ArrowDownward,
            label = "Получено",
            value = Format.formatBytes(stats.downlink),
            modifier = Modifier.weight(1f)
        )
        StatTile(
            icon = Icons.Rounded.ArrowUpward,
            label = "Отправлено",
            value = Format.formatBytes(stats.uplink),
            modifier = Modifier.weight(1f)
        )
    }
}
