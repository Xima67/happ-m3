package com.happm3.vpn.ui

import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.ContentPaste
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Shield
import androidx.compose.material.icons.rounded.Speed
import androidx.compose.material.icons.rounded.SwapVert
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.happm3.vpn.model.Profile
import com.happm3.vpn.util.ProfileSorter

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ServersScreen(
    profiles: List<Profile>,
    selectedId: String?,
    pings: Map<String, Long>,
    busy: Boolean,
    hasSubscription: Boolean,
    sortByPing: Boolean,
    onSortByPingChange: (Boolean) -> Unit,
    onSelect: (String) -> Unit,
    onPing: (String) -> Unit,
    onPingAll: () -> Unit,
    onDelete: (String) -> Unit,
    onImport: (String) -> Unit,
    onRefreshSubscription: () -> Unit,
    modifier: Modifier = Modifier
) {
    var showAdd by remember { mutableStateOf(false) }
    var showSortMenu by remember { mutableStateOf(false) }
    val displayProfiles = remember(profiles, pings, sortByPing) {
        ProfileSorter.sort(profiles, pings, sortByPing)
    }

    Scaffold(
        modifier = modifier.fillMaxSize(),
        containerColor = Color.Transparent,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            TopAppBar(
                title = { Text("Серверы") },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = Color.Transparent
                ),
                actions = {
                    Box {
                        IconButton(onClick = { showSortMenu = true }) {
                            Icon(
                                Icons.Rounded.SwapVert,
                                contentDescription = "Сортировка",
                                tint = if (sortByPing) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        DropdownMenu(
                            expanded = showSortMenu,
                            onDismissRequest = { showSortMenu = false }
                        ) {
                            DropdownMenuItem(
                                text = { Text("По имени (А–Я)") },
                                onClick = {
                                    onSortByPingChange(false)
                                    showSortMenu = false
                                },
                                leadingIcon = {
                                    if (!sortByPing) Icon(Icons.Rounded.Check, contentDescription = null)
                                }
                            )
                            DropdownMenuItem(
                                text = { Text("По пингу (быстрые сверху)") },
                                onClick = {
                                    onSortByPingChange(true)
                                    showSortMenu = false
                                },
                                leadingIcon = {
                                    if (sortByPing) Icon(Icons.Rounded.Check, contentDescription = null)
                                }
                            )
                        }
                    }
                    if (hasSubscription) {
                        IconButton(onClick = onRefreshSubscription, enabled = !busy) {
                            Icon(Icons.Rounded.Refresh, contentDescription = "Обновить подписку")
                        }
                    }
                    IconButton(onClick = { showAdd = true }) {
                        Icon(Icons.Rounded.Add, contentDescription = "Добавить сервер")
                    }
                }
            )
        }
    ) { padding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
        ) {
            if (profiles.isNotEmpty()) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 2.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    FilterChip(
                        selected = sortByPing,
                        onClick = { onSortByPingChange(!sortByPing) },
                        label = { Text(if (sortByPing) "По пингу" else "По имени") },
                        leadingIcon = {
                            Icon(
                                if (sortByPing) Icons.Rounded.Check else Icons.Rounded.SwapVert,
                                contentDescription = null,
                                modifier = Modifier.size(16.dp)
                            )
                        }
                    )
                    Spacer(Modifier.weight(1f))
                    TextButton(onClick = onPingAll, enabled = !busy) {
                        Icon(Icons.Rounded.Speed, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Проверить все")
                    }
                }
            }
            if (busy) {
                LinearProgressIndicator(modifier = Modifier.fillMaxWidth())
            }
            if (profiles.isEmpty()) {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxWidth(),
                    contentAlignment = Alignment.Center
                ) {
                    EmptyState(
                        icon = Icons.Rounded.Shield,
                        title = "Список серверов пуст",
                        description = "Добавьте ссылку vless://, vmess://, trojan://, ss:// или ссылку на подписку",
                        actionLabel = "Добавить сервер",
                        onAction = { showAdd = true }
                    )
                }
            } else {
                LazyColumn(
                    modifier = Modifier.fillMaxSize(),
                    contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    items(displayProfiles, key = { it.id }) { profile ->
                        ServerCard(
                            profile = profile,
                            selected = profile.id == selectedId,
                            ping = pings[profile.id],
                            onClick = { onSelect(profile.id) },
                            onPing = { onPing(profile.id) },
                            onDelete = { onDelete(profile.id) }
                        )
                    }
                    item { Spacer(Modifier.height(8.dp)) }
                }
            }
        }
    }

    if (showAdd) {
        AddServerDialog(
            onDismiss = { showAdd = false },
            onAdd = { text ->
                onImport(text)
                showAdd = false
            }
        )
    }
}

@Composable
private fun ServerCard(
    profile: Profile,
    selected: Boolean,
    ping: Long?,
    onClick: () -> Unit,
    onPing: () -> Unit,
    onDelete: () -> Unit
) {
    val scheme = MaterialTheme.colorScheme
    Card(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(22.dp),
        colors = CardDefaults.cardColors(
            containerColor = if (selected) {
                scheme.primaryContainer.copy(alpha = if (LocalLiquidGlass.current) 0.42f else 0.55f)
            } else {
                glassContainerColor(scheme.surfaceContainerLow)
            }
        ),
        border = glassBorder(selected = selected)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(onClick = onClick)
                .padding(start = 4.dp, end = 4.dp, top = 10.dp, bottom = 10.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            RadioButton(selected = selected, onClick = onClick)
            Column(
                modifier = Modifier
                    .weight(1f)
                    .padding(horizontal = 4.dp)
            ) {
                Text(
                    text = profile.name,
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis
                )
                Spacer(Modifier.height(2.dp))
                Text(
                    text = "${profile.protocol.uppercase()} · ${profile.address}:${profile.port}",
                    style = MaterialTheme.typography.bodySmall,
                    color = scheme.onSurfaceVariant,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Spacer(Modifier.height(6.dp))
                PingBadge(ping = ping, onClick = onPing)
            }
            IconButton(onClick = onDelete) {
                Icon(
                    Icons.Rounded.DeleteOutline,
                    contentDescription = "Удалить",
                    tint = scheme.onSurfaceVariant
                )
            }
        }
    }
}

@Composable
private fun AddServerDialog(
    onDismiss: () -> Unit,
    onAdd: (String) -> Unit
) {
    val clipboard = LocalClipboardManager.current
    var text by remember { mutableStateOf("") }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Добавить сервер") },
        text = {
            Column {
                OutlinedTextField(
                    value = text,
                    onValueChange = { text = it },
                    modifier = Modifier
                        .fillMaxWidth()
                        .heightIn(min = 120.dp),
                    placeholder = { Text("vless://…, vmess://…, trojan://…, ss://… или URL подписки") },
                    minLines = 4,
                    maxLines = 8
                )
                Spacer(Modifier.height(8.dp))
                TextButton(onClick = {
                    val pasted = clipboard.getText()?.text
                    if (!pasted.isNullOrBlank()) text = pasted
                }) {
                    Icon(Icons.Rounded.ContentPaste, contentDescription = null, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(6.dp))
                    Text("Вставить из буфера")
                }
            }
        },
        confirmButton = {
            Button(onClick = { onAdd(text) }, enabled = text.isNotBlank()) {
                Text("Добавить")
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text("Отмена")
            }
        }
    )
}
