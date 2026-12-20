package com.happm3.vpn.ui

import android.os.Build
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material.icons.rounded.Wallpaper
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Slider
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.happm3.vpn.model.AppSettings
import com.happm3.vpn.update.UpdateUiState

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsScreen(
    settings: AppSettings,
    busy: Boolean,
    coreVersion: String,
    updateState: UpdateUiState,
    hasCustomBackground: Boolean,
    versionName: String,
    versionCode: Int,
    onThemeModeChange: (String) -> Unit,
    onSeedColorChange: (Int) -> Unit,
    onDynamicColorChange: (Boolean) -> Unit,
    onLiquidGlassChange: (Boolean) -> Unit,
    onMtuChange: (Int) -> Unit,
    onSubscriptionUrlChange: (String) -> Unit,
    onRefreshSubscription: () -> Unit,
    onPickBackground: () -> Unit,
    onClearBackground: () -> Unit,
    onUpdateUrlChange: (String) -> Unit,
    onAutoCheckUpdatesChange: (Boolean) -> Unit,
    onCheckForUpdates: () -> Unit,
    onCancelUpdateDownload: () -> Unit,
    modifier: Modifier = Modifier
) {
    val scheme = MaterialTheme.colorScheme
    var showCustomColor by remember { mutableStateOf(false) }
    val presetColors = remember {
        listOf(
            0xFF6750A4, 0xFF0B57D0, 0xFF00658F, 0xFF006E1C,
            0xFF7D5260, 0xFF8E4E00, 0xFFB3261E, 0xFF984061
        ).map { it.toInt() }
    }

    var hue by remember { mutableFloatStateOf(0f) }
    var sat by remember { mutableFloatStateOf(0.5f) }
    var light by remember { mutableFloatStateOf(0.5f) }
    LaunchedEffect(showCustomColor, settings.seedColor) {
        if (showCustomColor) {
            val (h, s, l) = colorToHsl(Color(settings.seedColor))
            hue = h
            sat = s.coerceIn(0.2f, 1f)
            light = l.coerceIn(0.25f, 0.75f)
        }
    }

    var mtuText by remember(settings.mtu) { mutableStateOf(settings.mtu.toString()) }
    var mtuFocused by remember { mutableStateOf(false) }

    Scaffold(
        modifier = modifier.fillMaxSize(),
        containerColor = Color.Transparent,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            TopAppBar(
                title = { Text("Настройки") },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = Color.Transparent)
            )
        }
    ) { padding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            SectionCard(title = "Оформление") {
                Text("Тема", style = MaterialTheme.typography.bodyMedium)
                Spacer(Modifier.height(8.dp))
                val modes = listOf("system" to "Системная", "light" to "Светлая", "dark" to "Тёмная")
                SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                    modes.forEachIndexed { index, (value, label) ->
                        SegmentedButton(
                            selected = settings.themeMode == value,
                            onClick = { onThemeModeChange(value) },
                            shape = SegmentedButtonDefaults.itemShape(index = index, count = modes.size),
                            icon = {}
                        ) {
                            Text(label, maxLines = 1)
                        }
                    }
                }

                Spacer(Modifier.height(16.dp))
                Text("Цвет акцента", style = MaterialTheme.typography.bodyMedium)
                Spacer(Modifier.height(10.dp))
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    presetColors.forEach { color ->
                        val selected = settings.seedColor == color
                        Box(
                            modifier = Modifier
                                .size(42.dp)
                                .clip(CircleShape)
                                .background(Color(color))
                                .border(
                                    width = if (selected) 3.dp else 1.dp,
                                    color = if (selected) scheme.onSurface else scheme.outlineVariant,
                                    shape = CircleShape
                                )
                                .clickable { onSeedColorChange(color) },
                            contentAlignment = Alignment.Center
                        ) {
                            if (selected) {
                                Icon(
                                    Icons.Rounded.Check,
                                    contentDescription = "Выбран",
                                    tint = if (Color(color).luminance() > 0.5f) Color.Black else Color.White,
                                    modifier = Modifier.size(20.dp)
                                )
                            }
                        }
                    }
                }

                Spacer(Modifier.height(10.dp))
                TextButton(
                    onClick = { showCustomColor = !showCustomColor },
                    contentPadding = PaddingValues(0.dp)
                ) {
                    Icon(Icons.Rounded.Tune, contentDescription = null, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(6.dp))
                    Text(if (showCustomColor) "Скрыть свой цвет" else "Настроить свой цвет")
                }
                AnimatedVisibility(visible = showCustomColor) {
                    Column {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Box(
                                Modifier
                                    .size(36.dp)
                                    .clip(CircleShape)
                                    .background(Color.hsl(hue, sat, light))
                                    .border(1.dp, scheme.outlineVariant, CircleShape)
                            )
                            Spacer(Modifier.width(12.dp))
                            Text(
                                "Предпросмотр",
                                style = MaterialTheme.typography.bodySmall,
                                color = scheme.onSurfaceVariant
                            )
                        }
                        Spacer(Modifier.height(8.dp))
                        Text("Оттенок: ${hue.toInt()}°", style = MaterialTheme.typography.labelMedium)
                        Slider(
                            value = hue,
                            onValueChange = {
                                hue = it
                                onSeedColorChange(Color.hsl(hue, sat, light).toArgb())
                            },
                            valueRange = 0f..360f
                        )
                        Text("Насыщенность: ${(sat * 100).toInt()}%", style = MaterialTheme.typography.labelMedium)
                        Slider(
                            value = sat,
                            onValueChange = {
                                sat = it
                                onSeedColorChange(Color.hsl(hue, sat, light).toArgb())
                            },
                            valueRange = 0.2f..1f
                        )
                        Text("Яркость: ${(light * 100).toInt()}%", style = MaterialTheme.typography.labelMedium)
                        Slider(
                            value = light,
                            onValueChange = {
                                light = it
                                onSeedColorChange(Color.hsl(hue, sat, light).toArgb())
                            },
                            valueRange = 0.25f..0.75f
                        )
                    }
                }

                Spacer(Modifier.height(8.dp))
                val dynamicSupported = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(Modifier.weight(1f)) {
                        Text("Динамические цвета", style = MaterialTheme.typography.bodyMedium)
                        Text(
                            text = if (dynamicSupported) "Использовать палитру обоев" else "Доступно на Android 12+",
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant
                        )
                    }
                    Switch(
                        checked = settings.dynamicColor && dynamicSupported,
                        onCheckedChange = onDynamicColorChange,
                        enabled = dynamicSupported
                    )
                }

                Spacer(Modifier.height(12.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(Modifier.weight(1f)) {
                        Text("Жидкое стекло", style = MaterialTheme.typography.bodyMedium)
                        Text(
                            text = "Полупрозрачные карточки, мягкие блики и размытие фона",
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant
                        )
                    }
                    Switch(
                        checked = settings.liquidGlass,
                        onCheckedChange = onLiquidGlassChange
                    )
                }
            }

            SectionCard(title = "Подключение") {
                OutlinedTextField(
                    value = mtuText,
                    onValueChange = { input ->
                        val digits = input.filter { it.isDigit() }.take(5)
                        mtuText = digits
                        digits.toIntOrNull()?.let { if (it in 576..9000) onMtuChange(it) }
                    },
                    label = { Text("MTU") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(
                        keyboardType = KeyboardType.Number,
                        imeAction = ImeAction.Done
                    ),
                    keyboardActions = KeyboardActions(onDone = { mtuText = settings.mtu.toString() }),
                    modifier = Modifier
                        .fillMaxWidth()
                        .onFocusChanged { state ->
                            if (mtuFocused && !state.isFocused) {
                                val v = mtuText.toIntOrNull()
                                if (v == null || v !in 576..9000) mtuText = settings.mtu.toString()
                            }
                            mtuFocused = state.isFocused
                        }
                )
                Spacer(Modifier.height(6.dp))
                Text(
                    "Размер MTU виртуального интерфейса (576–9000). По умолчанию 1500. Изменение применяется при следующем подключении.",
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant
                )
            }

            SectionCard(title = "Подписка") {
                OutlinedTextField(
                    value = settings.subscriptionUrl.orEmpty(),
                    onValueChange = onSubscriptionUrlChange,
                    label = { Text("URL подписки") },
                    placeholder = { Text("https://example.com/sub") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(
                        keyboardType = KeyboardType.Uri,
                        imeAction = ImeAction.Done
                    ),
                    modifier = Modifier.fillMaxWidth()
                )
                Spacer(Modifier.height(10.dp))
                Button(
                    onClick = onRefreshSubscription,
                    enabled = !busy && !settings.subscriptionUrl.isNullOrBlank(),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    if (busy) {
                        CircularProgressIndicator(
                            modifier = Modifier.size(18.dp),
                            strokeWidth = 2.dp,
                            color = LocalContentColor.current
                        )
                    } else {
                        Icon(Icons.Rounded.Refresh, contentDescription = null, modifier = Modifier.size(18.dp))
                    }
                    Spacer(Modifier.width(8.dp))
                    Text("Загрузить серверы из подписки")
                }
                Spacer(Modifier.height(6.dp))
                Text(
                    "Поддерживаются обычные подписки: base64-список или список ссылок vless://, vmess://, trojan://, ss://. Новые серверы добавляются к текущему списку.",
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant
                )
            }

            SectionCard(title = "Фон приложения") {
                Text(
                    text = if (hasCustomBackground) {
                        "Установлено своё фото — оно показывается на фоне всех экранов."
                    } else {
                        "Выберите фото из галереи, и оно станет фоном приложения."
                    },
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Button(
                        onClick = onPickBackground,
                        modifier = Modifier.weight(1f)
                    ) {
                        Icon(Icons.Rounded.Wallpaper, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(8.dp))
                        Text(if (hasCustomBackground) "Сменить фото" else "Выбрать фото")
                    }
                    if (hasCustomBackground) {
                        OutlinedButton(
                            onClick = onClearBackground,
                            modifier = Modifier.weight(1f)
                        ) {
                            Icon(Icons.Rounded.DeleteOutline, contentDescription = null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(8.dp))
                            Text("Убрать")
                        }
                    }
                }
            }

            SectionCard(title = "Обновления") {
                OutlinedTextField(
                    value = settings.updateUrl.orEmpty(),
                    onValueChange = onUpdateUrlChange,
                    label = { Text("Ссылка на обновление") },
                    placeholder = { Text("https://example.com/happm3/update.json") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(
                        keyboardType = KeyboardType.Uri,
                        imeAction = ImeAction.Done
                    ),
                    modifier = Modifier.fillMaxWidth()
                )
                Spacer(Modifier.height(6.dp))
                Text(
                    "Можно указать ссылку на update.json или напрямую на новый APK. Приложение проверит версию, скачает файл и запустит установку.",
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant
                )
                Spacer(Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(Modifier.weight(1f)) {
                        Text("Проверять при запуске", style = MaterialTheme.typography.bodyMedium)
                        Text(
                            "Автоматически, без навязчивых окон",
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant
                        )
                    }
                    Switch(
                        checked = settings.autoCheckUpdates,
                        onCheckedChange = onAutoCheckUpdatesChange
                    )
                }
                if (updateState.checking || updateState.downloading) {
                    Spacer(Modifier.height(8.dp))
                    val progress = updateState.progress
                    if (updateState.downloading && progress != null) {
                        LinearProgressIndicator(
                            progress = { progress },
                            modifier = Modifier.fillMaxWidth()
                        )
                    } else {
                        LinearProgressIndicator(modifier = Modifier.fillMaxWidth())
                    }
                    Spacer(Modifier.height(6.dp))
                    Text(
                        text = if (updateState.downloading) {
                            if (progress != null) "Загрузка обновления: ${(progress * 100).toInt()}%" else "Загрузка обновления…"
                        } else {
                            "Проверка обновлений…"
                        },
                        style = MaterialTheme.typography.bodySmall,
                        color = scheme.onSurfaceVariant
                    )
                }
                updateState.error?.let { error ->
                    Spacer(Modifier.height(8.dp))
                    Text(
                        "Ошибка: $error",
                        style = MaterialTheme.typography.bodySmall,
                        color = scheme.error
                    )
                }
                updateState.available?.let { info ->
                    if (!updateState.downloading) {
                        Spacer(Modifier.height(8.dp))
                        Text(
                            "Доступно обновление ${info.versionName}",
                            style = MaterialTheme.typography.bodyMedium,
                            color = scheme.primary
                        )
                    }
                }
                Spacer(Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Button(
                        onClick = onCheckForUpdates,
                        enabled = !updateState.checking && !updateState.downloading && !settings.updateUrl.isNullOrBlank(),
                        modifier = Modifier.weight(1f)
                    ) {
                        if (updateState.checking) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(18.dp),
                                strokeWidth = 2.dp,
                                color = LocalContentColor.current
                            )
                        } else {
                            Icon(Icons.Rounded.Refresh, contentDescription = null, modifier = Modifier.size(18.dp))
                        }
                        Spacer(Modifier.width(8.dp))
                        Text("Проверить обновления")
                    }
                    if (updateState.downloading) {
                        OutlinedButton(onClick = onCancelUpdateDownload) {
                            Text("Отмена")
                        }
                    }
                }
                Spacer(Modifier.height(6.dp))
                Text(
                    "Текущая версия: $versionName ($versionCode)",
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant
                )
            }

            SectionCard(title = "О приложении") {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Surface(
                        shape = CircleShape,
                        color = scheme.primaryContainer,
                        contentColor = scheme.onPrimaryContainer
                    ) {
                        Icon(
                            Icons.Rounded.Bolt,
                            contentDescription = null,
                            modifier = Modifier.padding(10.dp).size(22.dp)
                        )
                    }
                    Spacer(Modifier.width(12.dp))
                    Column {
                        Text(
                            "Happ M3",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.SemiBold
                        )
                        Text(
                            "Версия $versionName ($versionCode)",
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant
                        )
                    }
                }
                Spacer(Modifier.height(12.dp))
                Text(
                    "VPN-клиент в стиле Material 3 на базе ядра Xray. Поддерживает VLESS (включая Reality), VMess, Trojan и Shadowsocks.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = scheme.onSurfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = glassContainerColor(scheme.surfaceContainerHigh, alpha = 0.56f),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Row(
                        modifier = Modifier.padding(12.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            Icons.Rounded.Info,
                            contentDescription = null,
                            modifier = Modifier.size(18.dp),
                            tint = scheme.onSurfaceVariant
                        )
                        Spacer(Modifier.width(8.dp))
                        Text(
                            text = if (coreVersion.isBlank()) "Ядро: Xray" else "Ядро: $coreVersion",
                            style = MaterialTheme.typography.bodySmall,
                            color = scheme.onSurfaceVariant
                        )
                    }
                }
            }
            Spacer(Modifier.height(8.dp))
        }
    }
}
