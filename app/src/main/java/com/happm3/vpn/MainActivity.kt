package com.happm3.vpn

import android.Manifest
import android.app.Activity
import android.content.ClipData
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.viewModels
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Dns
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.core.content.FileProvider
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.happm3.vpn.model.AppSettings
import com.happm3.vpn.model.Profile
import com.happm3.vpn.ui.GlassSurface
import com.happm3.vpn.ui.HappTheme
import com.happm3.vpn.ui.HomeScreen
import com.happm3.vpn.ui.LiquidGlassBackdrop
import com.happm3.vpn.ui.LocalLiquidGlass
import com.happm3.vpn.ui.ServersScreen
import com.happm3.vpn.ui.SettingsScreen
import com.happm3.vpn.ui.SnowfallBackground
import com.happm3.vpn.util.createGlassBackground
import com.happm3.vpn.vpn.HappVpnService
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.io.FileOutputStream

class MainActivity : ComponentActivity() {

    private val viewModel: AppViewModel by viewModels()
    private var pendingProfileId: String? = null
    private var pendingInstallPath: String? = null

    private val vpnConsentLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        val id = pendingProfileId
        pendingProfileId = null
        if (result.resultCode == Activity.RESULT_OK && id != null) {
            HappVpnService.start(this, id)
        }
    }

    private val notificationPermissionLauncher = registerForActivityResult(ActivityResultContracts.RequestPermission()) { }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            notificationPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
        }
        setContent {
            val settings by viewModel.settings.collectAsStateWithLifecycle()
            val hasBackground by viewModel.hasCustomBackground.collectAsStateWithLifecycle()
            val backgroundRevision by viewModel.backgroundRevision.collectAsStateWithLifecycle()
            val glass = settings.liquidGlass
            val background by produceState<ImageBitmap?>(initialValue = null, hasBackground, backgroundRevision, glass) {
                value = if (!hasBackground) {
                    null
                } else {
                    withContext(Dispatchers.IO) {
                        val original = File(filesDir, "app_background.jpg")
                        val glassFile = File(filesDir, "app_background_glass.jpg")
                        val bitmap = if (glass) {
                            if (!glassFile.exists() && original.exists()) {
                                val source = BitmapFactory.decodeFile(original.absolutePath)
                                if (source != null) {
                                    val blurred = createGlassBackground(source)
                                    source.recycle()
                                    try {
                                        FileOutputStream(glassFile).use { out ->
                                            blurred.compress(Bitmap.CompressFormat.JPEG, 86, out)
                                        }
                                    } catch (_: Throwable) {
                                    }
                                    blurred
                                } else {
                                    null
                                }
                            } else if (glassFile.exists()) {
                                BitmapFactory.decodeFile(glassFile.absolutePath)
                            } else {
                                null
                            }
                        } else if (original.exists()) {
                            BitmapFactory.decodeFile(original.absolutePath)
                        } else {
                            null
                        }
                        bitmap?.asImageBitmap()
                    }
                }
            }
            val pickBackgroundLauncher = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
                if (uri != null) viewModel.setBackgroundFromUri(uri)
            }

            HappTheme(settings = settings) {
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(MaterialTheme.colorScheme.background)
                ) {
                    val photo = background
                    if (glass && photo == null) {
                        LiquidGlassBackdrop(Modifier.fillMaxSize())
                    }
                    if (photo != null) {
                        Image(
                            bitmap = photo,
                            contentDescription = null,
                            modifier = Modifier.fillMaxSize(),
                            contentScale = ContentScale.Crop
                        )
                        val scheme = MaterialTheme.colorScheme
                        val dark = scheme.background.luminance() < 0.5f
                        val scrim = if (dark) {
                            Brush.verticalGradient(
                                listOf(
                                    Color.Black.copy(alpha = if (glass) 0.34f else 0.42f),
                                    Color.Black.copy(alpha = if (glass) 0.68f else 0.72f)
                                )
                            )
                        } else {
                            Brush.verticalGradient(
                                listOf(
                                    scheme.background.copy(alpha = if (glass) 0.46f else 0.55f),
                                    scheme.background.copy(alpha = if (glass) 0.74f else 0.80f)
                                )
                            )
                        }
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .background(scrim)
                        )
                    }
                    SnowfallBackground(modifier = Modifier.fillMaxSize())
                    AppRoot(
                        viewModel = viewModel,
                        hasPhotoBackground = photo != null,
                        onConnect = { id -> requestConnect(id) },
                        onDisconnect = { HappVpnService.stop(this@MainActivity) },
                        onPickBackground = {
                            pickBackgroundLauncher.launch(
                                PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)
                            )
                        },
                        onInstallApk = { path -> installApk(path) }
                    )
                }
            }
        }
    }

    override fun onResume() {
        super.onResume()
        val path = pendingInstallPath
        if (path != null) {
            if (canInstallPackages()) {
                pendingInstallPath = null
                launchInstaller(path)
            }
            return
        }
        viewModel.autoCheckForUpdates()
        viewModel.autoRefreshSubscription()
    }

    private fun requestConnect(profileId: String) {
        try {
            val prepareIntent = VpnService.prepare(this)
            if (prepareIntent != null) {
                pendingProfileId = profileId
                vpnConsentLauncher.launch(prepareIntent)
            } else {
                HappVpnService.start(this, profileId)
            }
        } catch (t: Throwable) {
            viewModel.clearVpnError()
        }
    }

    private fun canInstallPackages(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.O || packageManager.canRequestPackageInstalls()

    private fun installApk(path: String) {
        if (!canInstallPackages()) {
            pendingInstallPath = path
            try {
                startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:$packageName")))
            } catch (t: Throwable) {
                pendingInstallPath = null
                Toast.makeText(this, "Не удалось открыть разрешение на установку: ${t.message}", Toast.LENGTH_LONG).show()
            }
            return
        }
        launchInstaller(path)
    }

    private fun launchInstaller(path: String) {
        try {
            val file = File(path)
            if (!file.exists()) {
                Toast.makeText(this, "Файл обновления не найден", Toast.LENGTH_LONG).show()
                return
            }
            val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", file)
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, "application/vnd.android.package-archive")
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
                clipData = ClipData.newUri(contentResolver, "HappM3 update", uri)
            }
            startActivity(intent)
        } catch (t: Throwable) {
            Toast.makeText(this, "Не удалось запустить установщик: ${t.message}", Toast.LENGTH_LONG).show()
        }
    }
}

@Composable
private fun AppRoot(
    viewModel: AppViewModel,
    hasPhotoBackground: Boolean,
    onConnect: (String) -> Unit,
    onDisconnect: () -> Unit,
    onPickBackground: () -> Unit,
    onInstallApk: (String) -> Unit
) {
    val profiles by viewModel.profiles.collectAsStateWithLifecycle()
    val settings by viewModel.settings.collectAsStateWithLifecycle()

    val selected = profiles.firstOrNull { it.id == settings.selectedId } ?: profiles.firstOrNull()
    val snackbarHostState = remember { SnackbarHostState() }
    val pagerState = rememberPagerState(pageCount = { 3 })
    val scope = rememberCoroutineScope()
    fun navigateTo(page: Int) {
        scope.launch { pagerState.animateScrollToPage(page) }
    }
    val glass = LocalLiquidGlass.current
    val navigationBarAlpha = if (hasPhotoBackground) 0.86f else 1f

    LaunchedEffect(Unit) {
        viewModel.events.collect { message ->
            snackbarHostState.currentSnackbarData?.dismiss()
            snackbarHostState.showSnackbar(message)
        }
    }

    LaunchedEffect(Unit) {
        viewModel.installRequests.collect { path ->
            onInstallApk(path)
        }
    }

    Scaffold(
        modifier = Modifier.fillMaxSize(),
        containerColor = Color.Transparent,
        contentWindowInsets = WindowInsets(0),
        snackbarHost = { SnackbarHost(snackbarHostState) },
        bottomBar = {
            if (glass) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .navigationBarsPadding()
                        .padding(horizontal = 12.dp, vertical = 8.dp)
                ) {
                    GlassSurface(
                        modifier = Modifier.fillMaxWidth(),
                        shape = RoundedCornerShape(30.dp),
                        color = MaterialTheme.colorScheme.surfaceContainer,
                        contentColor = MaterialTheme.colorScheme.onSurface,
                        elevation = 14.dp
                    ) {
                        NavigationBar(
                            containerColor = Color.Transparent,
                            tonalElevation = 0.dp,
                            windowInsets = WindowInsets(0),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            AppNavigationItems(
                                currentPage = pagerState.currentPage,
                                onNavigate = ::navigateTo
                            )
                        }
                    }
                }
            } else {
                NavigationBar(
                    containerColor = MaterialTheme.colorScheme.surfaceContainer.copy(
                        alpha = navigationBarAlpha
                    )
                ) {
                    AppNavigationItems(
                        currentPage = pagerState.currentPage,
                        onNavigate = ::navigateTo
                    )
                }
            }
        }
    ) { innerPadding ->
        Box(
            Modifier
                .fillMaxSize()
                .padding(innerPadding)
        ) {
            HorizontalPager(
                state = pagerState,
                modifier = Modifier.fillMaxSize(),
                beyondViewportPageCount = 1
            ) { currentTab ->
                when (currentTab) {
                    0 -> HomeTab(
                        viewModel = viewModel,
                        selected = selected,
                        onConnect = { selected?.let { onConnect(it.id) } },
                        onDisconnect = onDisconnect,
                        onOpenServers = { navigateTo(1) },
                        modifier = Modifier
                            .fillMaxSize()
                            .statusBarsPadding()
                    )
                    1 -> ServersTab(
                        viewModel = viewModel,
                        profiles = profiles,
                        selectedId = selected?.id,
                        hasSubscription = !settings.subscriptionUrl.isNullOrBlank(),
                        sortByPing = settings.sortByPing,
                        modifier = Modifier.fillMaxSize()
                    )
                    else -> SettingsTab(
                        viewModel = viewModel,
                        settings = settings,
                        onPickBackground = onPickBackground,
                        modifier = Modifier.fillMaxSize()
                    )
                }
            }
        }
    }

    UpdateDialogs(viewModel = viewModel)
}

@Composable
private fun RowScope.AppNavigationItems(
    currentPage: Int,
    onNavigate: (Int) -> Unit
) {
    NavigationBarItem(
        selected = currentPage == 0,
        onClick = { onNavigate(0) },
        icon = { Icon(Icons.Rounded.Home, contentDescription = null) },
        label = { Text("Главная") }
    )
    NavigationBarItem(
        selected = currentPage == 1,
        onClick = { onNavigate(1) },
        icon = { Icon(Icons.Rounded.Dns, contentDescription = null) },
        label = { Text("Серверы") }
    )
    NavigationBarItem(
        selected = currentPage == 2,
        onClick = { onNavigate(2) },
        icon = { Icon(Icons.Rounded.Settings, contentDescription = null) },
        label = { Text("Настройки") }
    )
}

@Composable
private fun HomeTab(
    viewModel: AppViewModel,
    selected: Profile?,
    onConnect: () -> Unit,
    onDisconnect: () -> Unit,
    onOpenServers: () -> Unit,
    modifier: Modifier = Modifier
) {
    val vpnState by viewModel.vpnState.collectAsStateWithLifecycle()
    val traffic = viewModel.traffic.collectAsStateWithLifecycle()
    HomeScreen(
        selected = selected,
        vpnState = vpnState,
        traffic = traffic,
        onConnect = onConnect,
        onDisconnect = onDisconnect,
        onOpenServers = onOpenServers,
        modifier = modifier
    )
}

@Composable
private fun ServersTab(
    viewModel: AppViewModel,
    profiles: List<Profile>,
    selectedId: String?,
    hasSubscription: Boolean,
    sortByPing: Boolean,
    modifier: Modifier = Modifier
) {
    val pings by viewModel.pings.collectAsStateWithLifecycle()
    val busy by viewModel.busy.collectAsStateWithLifecycle()
    ServersScreen(
        profiles = profiles,
        selectedId = selectedId,
        pings = pings,
        busy = busy,
        hasSubscription = hasSubscription,
        sortByPing = sortByPing,
        onSortByPingChange = viewModel::setSortByPing,
        onSelect = viewModel::selectProfile,
        onPing = viewModel::ping,
        onPingAll = viewModel::pingAll,
        onDelete = viewModel::deleteProfile,
        onImport = viewModel::importText,
        onRefreshSubscription = viewModel::refreshSubscription,
        modifier = modifier
    )
}

@Composable
private fun SettingsTab(
    viewModel: AppViewModel,
    settings: AppSettings,
    onPickBackground: () -> Unit,
    modifier: Modifier = Modifier
) {
    val busy by viewModel.busy.collectAsStateWithLifecycle()
    val coreVersion by viewModel.coreVersion.collectAsStateWithLifecycle()
    val updateState by viewModel.updateState.collectAsStateWithLifecycle()
    val hasCustomBackground by viewModel.hasCustomBackground.collectAsStateWithLifecycle()
    SettingsScreen(
        settings = settings,
        busy = busy,
        coreVersion = coreVersion,
        updateState = updateState,
        hasCustomBackground = hasCustomBackground,
        versionName = BuildConfig.VERSION_NAME,
        versionCode = BuildConfig.VERSION_CODE,
        onThemeModeChange = viewModel::setThemeMode,
        onSeedColorChange = viewModel::setSeedColor,
        onDynamicColorChange = viewModel::setDynamicColor,
        onLiquidGlassChange = viewModel::setLiquidGlass,
        onMtuChange = viewModel::setMtu,
        onSubscriptionUrlChange = viewModel::setSubscriptionUrl,
        onRefreshSubscription = viewModel::refreshSubscription,
        onPickBackground = onPickBackground,
        onClearBackground = viewModel::clearCustomBackground,
        onUpdateUrlChange = viewModel::setUpdateUrl,
        onAutoCheckUpdatesChange = viewModel::setAutoCheckUpdates,
        onCheckForUpdates = { viewModel.checkForUpdates(manual = true) },
        onCancelUpdateDownload = viewModel::cancelUpdateDownload,
        modifier = modifier
    )
}

@Composable
private fun UpdateDialogs(viewModel: AppViewModel) {
    val updateState by viewModel.updateState.collectAsStateWithLifecycle()
    val available = updateState.available

    LaunchedEffect(available?.versionCode, updateState.autoUpdate) {
        if (available != null && updateState.autoUpdate) {
            viewModel.downloadUpdate()
        }
    }

    if (available == null) return

    if (updateState.downloading || updateState.autoUpdate) {
        AlertDialog(
            onDismissRequest = {},
            title = { Text("Загрузка обновления") },
            text = {
                Column {
                    Text("Happ M3 ${available.versionName}")
                    Spacer(Modifier.height(12.dp))
                    val progress = updateState.progress
                    if (progress != null) {
                        LinearProgressIndicator(
                            progress = { progress },
                            modifier = Modifier.fillMaxWidth()
                        )
                    } else {
                        LinearProgressIndicator(modifier = Modifier.fillMaxWidth())
                    }
                    Spacer(Modifier.height(8.dp))
                    Text(if (progress != null) "Загружено ${(progress * 100).toInt()}%" else "Загрузка…")
                }
            },
            confirmButton = {
                TextButton(
                    onClick = viewModel::cancelUpdateDownload,
                    enabled = updateState.downloading
                ) {
                    Text("Отмена")
                }
            }
        )
    } else {
        AlertDialog(
            onDismissRequest = viewModel::dismissUpdate,
            title = { Text("Доступно обновление ${available.versionName}") },
            text = {
                Column {
                    Text("Установлена версия ${BuildConfig.VERSION_NAME} (${BuildConfig.VERSION_CODE})")
                    Spacer(Modifier.height(8.dp))
                    Text(available.notes ?: "Что нового — не указано.")
                }
            },
            confirmButton = {
                Button(onClick = viewModel::downloadUpdate) {
                    Text("Скачать и установить")
                }
            },
            dismissButton = {
                TextButton(onClick = viewModel::dismissUpdate) {
                    Text("Позже")
                }
            }
        )
    }
}
