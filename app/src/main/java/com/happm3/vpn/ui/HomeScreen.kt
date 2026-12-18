package com.happm3.vpn.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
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

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HomeScreen(
    selected: Profile?,
    vpnState: VpnUiState,
    traffic: TrafficStats,
    onConnect: () -> Unit,
    onDisconnect: () -> Unit,
    onOpenServers: () -> Unit,
    modifier: Modifier = Modifier
) {
    val status = vpnState.status
    val connected = status == VpnStatus.CONNECTED
    val transitional = status == VpnStatus.CONNECTING || status == VpnStatus.DISCONNECTING
    val scheme = MaterialTheme.colorScheme

    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(connected) {
        while (connected) {
            now = System.currentTimeMillis()
            delay(1000)
        }
    }
    val duration = if (connected && vpnState.connectedAt > 0) (now - vpnState.connectedAt).coerceAtLeast(0) else 0L

    Column(
        modifier = modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 12.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Spacer(Modifier.height(12.dp))

        Surface(
            shape = RoundedCornerShape(50),
            color = when (status) {
                VpnStatus.CONNECTED -> scheme.primaryContainer
                VpnStatus.CONNECTING, VpnStatus.DISCONNECTING -> scheme.tertiaryContainer
                else -> scheme.surfaceContainerHigh
            },
            contentColor = when (status) {
                VpnStatus.CONNECTED -> scheme.onPrimaryContainer
                VpnStatus.CONNECTING, VpnStatus.DISCONNECTING -> scheme.onTertiaryContainer
                else -> scheme.onSurfaceVariant
            }
        ) {
            Row(
                modifier = Modifier.padding(horizontal = 14.dp, vertical = 6.dp),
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

        Spacer(Modifier.height(28.dp))

        val buttonEnabled = !transitional && (connected || selected != null)
        val brush = if (connected) {
            Brush.linearGradient(listOf(scheme.primary, scheme.tertiary))
        } else {
            Brush.linearGradient(listOf(scheme.primaryContainer, scheme.surfaceContainerHighest))
        }
        val contentColor = if (connected) scheme.onPrimary else scheme.primary
        Box(
            modifier = Modifier
                .size(210.dp)
                .clip(CircleShape)
                .background(brush)
                .border(
                    width = 1.dp,
                    color = if (connected) Color.Transparent else scheme.outlineVariant,
                    shape = CircleShape
                )
                .clickable(enabled = buttonEnabled) {
                    if (connected) onDisconnect() else onConnect()
                },
            contentAlignment = Alignment.Center
        ) {
            Box(
                modifier = Modifier
                    .size(182.dp)
                    .border(
                        width = 1.dp,
                        color = contentColor.copy(alpha = 0.25f),
                        shape = CircleShape
                    ),
                contentAlignment = Alignment.Center
            ) {
                if (transitional) {
                    CircularProgressIndicator(
                        color = contentColor,
                        strokeWidth = 4.dp,
                        modifier = Modifier.size(72.dp)
                    )
                } else {
                    Icon(
                        imageVector = Icons.Rounded.PowerSettingsNew,
                        contentDescription = if (connected) "Отключить" else "Подключить",
                        modifier = Modifier.size(84.dp),
                        tint = contentColor
                    )
                }
            }
        }

        Spacer(Modifier.height(18.dp))
        Text(
            text = when {
                connected -> Format.formatDuration(duration)
                transitional -> "Пожалуйста, подождите"
                selected == null -> "Добавьте сервер, чтобы начать"
                else -> "Нажмите, чтобы подключиться"
            },
            style = if (connected) MaterialTheme.typography.headlineSmall else MaterialTheme.typography.bodyMedium,
            fontWeight = if (connected) FontWeight.SemiBold else FontWeight.Normal,
            color = if (connected) scheme.onSurface else scheme.onSurfaceVariant
        )

        Spacer(Modifier.height(28.dp))

        Card(
            onClick = onOpenServers,
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(24.dp),
            colors = CardDefaults.cardColors(containerColor = scheme.surfaceContainerLow)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth().padding(16.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Surface(
                    shape = CircleShape,
                    color = scheme.secondaryContainer,
                    contentColor = scheme.onSecondaryContainer
                ) {
                    Icon(
                        Icons.Rounded.Dns,
                        contentDescription = null,
                        modifier = Modifier.padding(10.dp).size(22.dp)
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

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            StatTile(
                icon = Icons.Rounded.ArrowDownward,
                label = "Получено",
                value = Format.formatBytes(traffic.downlink),
                modifier = Modifier.weight(1f)
            )
            StatTile(
                icon = Icons.Rounded.ArrowUpward,
                label = "Отправлено",
                value = Format.formatBytes(traffic.uplink),
                modifier = Modifier.weight(1f)
            )
        }

        val error = vpnState.error
        if (!error.isNullOrBlank()) {
            Spacer(Modifier.height(12.dp))
            Card(
                modifier = Modifier.fillMaxWidth(),
                shape = RoundedCornerShape(20.dp),
                colors = CardDefaults.cardColors(
                    containerColor = scheme.errorContainer,
                    contentColor = scheme.onErrorContainer
                )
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
}
