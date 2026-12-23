package com.happm3.vpn

import android.app.Application
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageDecoder
import android.net.Uri
import android.os.Build
import androidx.core.content.pm.PackageInfoCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.happm3.vpn.core.LinkParser
import com.happm3.vpn.core.Prefs
import com.happm3.vpn.core.XrayConfig
import com.happm3.vpn.model.AppSettings
import com.happm3.vpn.model.Profile
import com.happm3.vpn.update.UpdateManifest
import com.happm3.vpn.update.UpdateManifestParser
import com.happm3.vpn.update.UpdateUiState
import com.happm3.vpn.util.createGlassBackground
import com.happm3.vpn.vpn.TrafficStats
import com.happm3.vpn.vpn.VpnState
import com.happm3.vpn.vpn.VpnUiState
import go.Seq
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import libv2ray.Libv2ray
import java.io.File
import java.io.FileOutputStream
import java.net.HttpURLConnection
import java.net.URI
import java.net.URL
import java.security.MessageDigest
import java.util.Locale

class AppViewModel(application: Application) : AndroidViewModel(application) {

    private val app: Application = application

    private val _profiles = MutableStateFlow<List<Profile>>(emptyList())
    val profiles: StateFlow<List<Profile>> = _profiles.asStateFlow()

    private val _settings = MutableStateFlow(AppSettings())
    val settings: StateFlow<AppSettings> = _settings.asStateFlow()

    private val _pings = MutableStateFlow<Map<String, Long>>(emptyMap())
    val pings: StateFlow<Map<String, Long>> = _pings.asStateFlow()

    private val _busy = MutableStateFlow(false)
    val busy: StateFlow<Boolean> = _busy.asStateFlow()

    private val _coreVersion = MutableStateFlow("")
    val coreVersion: StateFlow<String> = _coreVersion.asStateFlow()

    private val _hasCustomBackground = MutableStateFlow(backgroundFile.exists())
    val hasCustomBackground: StateFlow<Boolean> = _hasCustomBackground.asStateFlow()

    private val _backgroundRevision = MutableStateFlow(0)
    val backgroundRevision: StateFlow<Int> = _backgroundRevision.asStateFlow()

    private val _updateState = MutableStateFlow(UpdateUiState())
    val updateState: StateFlow<UpdateUiState> = _updateState.asStateFlow()

    private val _installRequests = MutableSharedFlow<String>(extraBufferCapacity = 2)
    val installRequests: SharedFlow<String> = _installRequests.asSharedFlow()

    private val _events = MutableSharedFlow<String>(extraBufferCapacity = 16)
    val events: SharedFlow<String> = _events.asSharedFlow()

    val vpnState: StateFlow<VpnUiState> = VpnState.state
    val traffic: StateFlow<TrafficStats> = VpnState.traffic

    private var updateJob: Job? = null
    private var lastAutoCheckAt = 0L
    private var lastSubscriptionRefreshAt = 0L
    private val pingJobs = mutableMapOf<String, Job>()
    private val pingSemaphore = Semaphore(PING_CONCURRENCY)

    private val backgroundFile: File
        get() = File(app.filesDir, BACKGROUND_FILE)

    private val glassBackgroundFile: File
        get() = File(app.filesDir, GLASS_BACKGROUND_FILE)

    init {
        val loadedProfiles = Prefs.loadProfiles(app)
        val loadedSettings = Prefs.loadSettings(app)
        _profiles.value = loadedProfiles
        _settings.value = loadedSettings
        if (loadedProfiles.isNotEmpty() &&
            (loadedSettings.selectedId == null || loadedProfiles.none { it.id == loadedSettings.selectedId })
        ) {
            val updated = loadedSettings.copy(selectedId = loadedProfiles.first().id)
            _settings.value = updated
            Prefs.saveSettings(app, updated)
        }
        viewModelScope.launch(Dispatchers.IO) {
            try {
                Seq.setContext(app)
            } catch (_: Throwable) {
            }
            try {
                _coreVersion.value = Libv2ray.checkVersionX()
            } catch (_: Throwable) {
                _coreVersion.value = ""
            }
        }
    }

    fun clearVpnError() {
        VpnState.clearError()
    }

    fun importText(text: String) {
        val trimmed = text.trim()
        if (trimmed.isEmpty()) {
            emit("Вставьте ссылку или содержимое подписки")
            return
        }
        viewModelScope.launch {
            _busy.value = true
            try {
                val content = if (trimmed.startsWith("http://", true) || trimmed.startsWith("https://", true)) {
                    withContext(Dispatchers.IO) { fetchUrl(trimmed) }
                } else {
                    trimmed
                }
                val parsed = withContext(Dispatchers.Default) { LinkParser.parseLinks(content) }
                if (parsed.isEmpty()) {
                    emit("Не удалось распознать ссылку или подписку")
                } else {
                    val added = mergeProfiles(parsed)
                    emit("Добавлено серверов: $added")
                }
            } catch (t: Throwable) {
                emit("Ошибка загрузки: ${t.message ?: "неизвестная ошибка"}")
            } finally {
                _busy.value = false
            }
        }
    }

    fun refreshSubscription() = refreshSubscription(silent = false)

    fun autoRefreshSubscription() {
        val url = _settings.value.subscriptionUrl?.trim().orEmpty()
        if (url.isEmpty() || _busy.value) return
        val now = System.currentTimeMillis()
        if (now - lastSubscriptionRefreshAt < SUBSCRIPTION_REFRESH_THROTTLE_MS) return
        lastSubscriptionRefreshAt = now
        refreshSubscription(silent = true)
    }

    private fun refreshSubscription(silent: Boolean) {
        val url = _settings.value.subscriptionUrl?.trim().orEmpty()
        if (url.isEmpty()) {
            if (!silent) emit("Укажите URL подписки в настройках")
            return
        }
        if (_busy.value) {
            if (!silent) emit("Дождитесь завершения текущей операции")
            return
        }
        lastSubscriptionRefreshAt = System.currentTimeMillis()
        viewModelScope.launch {
            _busy.value = true
            try {
                val content = withContext(Dispatchers.IO) { fetchUrl(url) }
                val parsed = withContext(Dispatchers.Default) { LinkParser.parseLinks(content) }
                if (parsed.isEmpty()) {
                    if (!silent) emit("Подписка не содержит поддерживаемых серверов")
                } else {
                    val added = mergeProfiles(parsed)
                    if (!silent) emit("Подписка обновлена, новых серверов: $added")
                }
            } catch (t: Throwable) {
                if (!silent) emit("Ошибка загрузки подписки: ${t.message ?: "неизвестная ошибка"}")
            } finally {
                _busy.value = false
            }
        }
    }

    private fun mergeProfiles(incoming: List<Profile>): Int {
        val current = _profiles.value.toMutableList()
        val indexById = current.withIndex().associate { (i, p) -> p.id to i }.toMutableMap()
        val changedIds = mutableSetOf<String>()
        var added = 0
        incoming.forEach { p ->
            val idx = indexById[p.id]
            if (idx != null) {
                if (current[idx] != p) changedIds.add(p.id)
                current[idx] = p
            } else {
                indexById[p.id] = current.size
                current.add(p)
                added++
            }
        }
        _profiles.value = current
        if (changedIds.isNotEmpty()) _pings.value = _pings.value - changedIds
        Prefs.saveProfiles(app, current)
        ensureSelection(current)
        return added
    }

    private fun ensureSelection(list: List<Profile>) {
        val s = _settings.value
        if (s.selectedId == null || list.none { it.id == s.selectedId }) {
            val updated = s.copy(selectedId = list.firstOrNull()?.id)
            _settings.value = updated
            Prefs.saveSettings(app, updated)
        }
    }

    fun deleteProfile(id: String) {
        pingJobs.remove(id)?.cancel()
        val current = _profiles.value.filterNot { it.id == id }
        _profiles.value = current
        _pings.value = _pings.value - id
        Prefs.saveProfiles(app, current)
        ensureSelection(current)
        emit("Сервер удалён")
    }

    fun selectProfile(id: String) {
        val updated = _settings.value.copy(selectedId = id)
        _settings.value = updated
        Prefs.saveSettings(app, updated)
    }

    fun ping(profileId: String) {
        val profile = _profiles.value.firstOrNull { it.id == profileId } ?: return
        if (pingJobs[profileId]?.isActive == true) return
        _pings.value = _pings.value + (profileId to PING_PENDING)
        launchPingJob(profile)
    }

    fun pingAll() {
        val targets = _profiles.value.filter { pingJobs[it.id]?.isActive != true }
        if (targets.isEmpty()) return
        _pings.value = _pings.value + targets.associate { it.id to PING_PENDING }
        targets.forEach { launchPingJob(it) }
    }

    private fun launchPingJob(profile: Profile) {
        val job = viewModelScope.launch(start = CoroutineStart.LAZY) {
            val result = try {
                pingSemaphore.withPermit { measure(profile) }
            } catch (t: CancellationException) {
                throw t
            } catch (_: Throwable) {
                -1L
            }
            if (_profiles.value.any { it.id == profile.id }) {
                _pings.value = _pings.value + (profile.id to result)
            }
        }
        pingJobs[profile.id] = job
        job.invokeOnCompletion {
            if (pingJobs[profile.id] === job) pingJobs.remove(profile.id)
        }
        job.start()
    }

    private suspend fun measure(profile: Profile): Long = withContext(Dispatchers.IO) {
        try {
            val config = XrayConfig.buildDelayTestConfig(profile.outboundJson)
            val delay = Libv2ray.measureOutboundDelay(config, PING_URL)
            if (delay >= 0) delay else -1L
        } catch (t: Throwable) {
            -1L
        }
    }

    fun setThemeMode(mode: String) = updateSettings { it.copy(themeMode = mode) }

    fun setSeedColor(color: Int) = updateSettings { it.copy(seedColor = color) }

    fun setDynamicColor(enabled: Boolean) = updateSettings { it.copy(dynamicColor = enabled) }

    fun setLiquidGlass(enabled: Boolean) = updateSettings { it.copy(liquidGlass = enabled) }

    fun setMtu(mtu: Int) = updateSettings { it.copy(mtu = mtu.coerceIn(576, 9000)) }

    fun setSubscriptionUrl(url: String) {
        updateSettings { it.copy(subscriptionUrl = url.ifBlank { null }) }
    }

    fun setSortByPing(enabled: Boolean) = updateSettings { it.copy(sortByPing = enabled) }

    fun setUpdateUrl(url: String) = updateSettings { it.copy(updateUrl = url.trim().ifBlank { null }) }

    fun setAutoCheckUpdates(enabled: Boolean) {
        updateSettings { it.copy(autoCheckUpdates = enabled) }
        if (enabled) autoCheckForUpdates()
    }

    fun autoCheckForUpdates() {
        val now = System.currentTimeMillis()
        if (now - lastAutoCheckAt < AUTO_CHECK_THROTTLE_MS) return
        val settings = _settings.value
        val state = _updateState.value
        if (!settings.autoCheckUpdates || settings.updateUrl.isNullOrBlank()) return
        if (state.available != null || state.checking || state.downloading) return
        lastAutoCheckAt = now
        checkForUpdates(manual = false)
    }

    fun setBackgroundFromUri(uri: Uri) {
        viewModelScope.launch {
            val imported = withContext(Dispatchers.IO) {
                val bitmap = try {
                    decodeBackground(uri)
                } catch (_: Throwable) {
                    null
                } ?: return@withContext false
                try {
                    val tmp = File(app.filesDir, "app_background.tmp")
                    FileOutputStream(tmp).use { out -> bitmap.compress(Bitmap.CompressFormat.JPEG, 88, out) }
                    val dest = backgroundFile
                    if (dest.exists()) dest.delete()
                    if (!tmp.renameTo(dest)) {
                        tmp.copyTo(dest, overwrite = true)
                        tmp.delete()
                    }
                    val glassTmp = File(app.filesDir, "app_background_glass.tmp")
                    try {
                        val blurred = createGlassBackground(bitmap)
                        try {
                            FileOutputStream(glassTmp).use { out -> blurred.compress(Bitmap.CompressFormat.JPEG, 86, out) }
                            val glassDest = glassBackgroundFile
                            if (glassDest.exists()) glassDest.delete()
                            if (!glassTmp.renameTo(glassDest)) {
                                glassTmp.copyTo(glassDest, overwrite = true)
                                glassTmp.delete()
                            }
                        } finally {
                            blurred.recycle()
                        }
                    } catch (_: Throwable) {
                        glassTmp.delete()
                        glassBackgroundFile.delete()
                    }
                    true
                } catch (_: Throwable) {
                    false
                } finally {
                    bitmap.recycle()
                }
            }
            if (imported) {
                _hasCustomBackground.value = true
                _backgroundRevision.value += 1
                emit("Фон приложения установлен")
            } else {
                emit("Не удалось открыть изображение")
            }
        }
    }

    fun clearCustomBackground() {
        viewModelScope.launch {
            withContext(Dispatchers.IO) {
                backgroundFile.delete()
                glassBackgroundFile.delete()
            }
            _hasCustomBackground.value = false
            _backgroundRevision.value += 1
            emit("Фон приложения убран")
        }
    }

    private fun decodeBackground(uri: Uri): Bitmap? {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            val source = ImageDecoder.createSource(app.contentResolver, uri)
            return ImageDecoder.decodeBitmap(source) { decoder, info, _ ->
                decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
                val maxDim = maxOf(info.size.width, info.size.height)
                if (maxDim > MAX_BACKGROUND_DIM) {
                    val scale = MAX_BACKGROUND_DIM.toFloat() / maxDim
                    val width = (info.size.width * scale).toInt().coerceAtLeast(1)
                    val height = (info.size.height * scale).toInt().coerceAtLeast(1)
                    decoder.setTargetSize(width, height)
                }
            }
        }

        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        app.contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
        if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
        var sample = 1
        while (maxOf(bounds.outWidth, bounds.outHeight) / (sample * 2) >= MAX_BACKGROUND_DIM) {
            sample *= 2
        }
        val options = BitmapFactory.Options().apply { inSampleSize = sample }
        return app.contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, options) }
    }

    fun checkForUpdates(manual: Boolean = true) {
        val url = _settings.value.updateUrl?.trim().orEmpty()
        if (url.isEmpty()) {
            if (manual) emit("Укажите ссылку на обновление в настройках")
            return
        }
        if (!UpdateManifestParser.isHttpUrl(url)) {
            if (manual) emit("Ссылка на обновление должна начинаться с http:// или https://")
            return
        }
        updateJob?.cancel()
        updateJob = viewModelScope.launch {
            _updateState.value = UpdateUiState(checking = true)
            try {
                val manifestJson = withContext(Dispatchers.IO) { probeUpdateSource(url) }
                if (manifestJson != null) {
                    val manifest = UpdateManifestParser.parse(manifestJson, url)
                    if (manifest.versionCode <= currentVersionCode()) {
                        _updateState.value = UpdateUiState()
                        if (manual) emit("У вас последняя версия (${BuildConfig.VERSION_NAME})")
                    } else {
                        _updateState.value = UpdateUiState(available = manifest, autoUpdate = !manual)
                    }
                    return@launch
                }

                _updateState.value = UpdateUiState(downloading = true, progress = 0f)
                val dest = prepareUpdateFile("direct-update.apk")
                withContext(Dispatchers.IO) {
                    downloadToFile(url, dest) { progress ->
                        _updateState.value = UpdateUiState(downloading = true, progress = progress)
                    }
                }
                val (code, name) = withContext(Dispatchers.IO) { inspectApk(dest) }
                if (code <= currentVersionCode()) {
                    dest.delete()
                    _updateState.value = UpdateUiState()
                    if (manual) emit("У вас последняя версия (${BuildConfig.VERSION_NAME})")
                } else {
                    val manifest = UpdateManifest(
                        versionCode = code,
                        versionName = name,
                        apkUrl = url,
                        sha256 = withContext(Dispatchers.IO) { sha256(dest) },
                        notes = "Загружено по прямой ссылке"
                    )
                    _updateState.value = UpdateUiState(
                        available = manifest,
                        localApkPath = dest.absolutePath,
                        autoUpdate = !manual
                    )
                }
            } catch (t: Throwable) {
                if (t is CancellationException) {
                    _updateState.value = UpdateUiState()
                    throw t
                }
                val message = t.message ?: "неизвестная ошибка"
                _updateState.value = UpdateUiState(error = message)
                if (manual) emit("Не удалось проверить обновления: $message")
            }
        }
    }

    fun downloadUpdate() {
        val state = _updateState.value
        val manifest = state.available ?: return
        val localPath = state.localApkPath
        if (localPath != null && File(localPath).exists()) {
            _updateState.value = UpdateUiState()
            _installRequests.tryEmit(localPath)
            return
        }
        updateJob?.cancel()
        updateJob = viewModelScope.launch {
            _updateState.value = UpdateUiState(available = manifest, downloading = true, progress = 0f)
            val dest = prepareUpdateFile("update-${manifest.versionCode}.apk")
            try {
                withContext(Dispatchers.IO) {
                    downloadToFile(manifest.apkUrl, dest) { progress ->
                        _updateState.value = UpdateUiState(available = manifest, downloading = true, progress = progress)
                    }
                    if (!manifest.sha256.isNullOrBlank() && !sha256(dest).equals(manifest.sha256, ignoreCase = true)) {
                        throw IllegalStateException("Контрольная сумма APK не совпадает")
                    }
                    val (code, name) = inspectApk(dest)
                    if (code < manifest.versionCode) {
                        throw IllegalStateException("Скачанный APK старее заявленного (${name.ifEmpty { code.toString() }})")
                    }
                    if (code <= currentVersionCode()) {
                        throw IllegalStateException("Скачанный APK не новее установленной версии")
                    }
                }
                _updateState.value = UpdateUiState()
                _installRequests.tryEmit(dest.absolutePath)
                emit("Обновление загружено, запускаю установщик")
            } catch (t: Throwable) {
                dest.delete()
                if (t is CancellationException) {
                    _updateState.value = UpdateUiState()
                    emit("Загрузка обновления отменена")
                    return@launch
                }
                val message = t.message ?: "неизвестная ошибка"
                _updateState.value = UpdateUiState(error = message)
                emit("Ошибка обновления: $message")
            }
        }
    }

    fun cancelUpdateDownload() {
        if (_updateState.value.downloading) {
            updateJob?.cancel()
        }
    }

    fun dismissUpdate() {
        if (!_updateState.value.downloading) {
            _updateState.value = UpdateUiState()
        }
    }

    private fun probeUpdateSource(url: String): String? {
        val conn = openUpdateConnection(url, readTimeoutMs = 20000)
        try {
            val code = conn.responseCode
            if (code !in 200..299) throw IllegalStateException("Сервер обновлений ответил HTTP $code")
            val path = try {
                URI(url).path?.lowercase(Locale.US).orEmpty()
            } catch (_: Exception) {
                ""
            }
            val contentType = conn.contentType?.lowercase(Locale.US).orEmpty()
            val isManifest = path.endsWith(".json") || contentType.contains("json") ||
                contentType.startsWith("text/") || contentType.contains("xml")
            if (!isManifest) return null
            val text = conn.inputStream.use { it.readBytes().toString(Charsets.UTF_8) }.trim()
            if (!text.startsWith("{")) throw IllegalStateException("Файл обновления должен быть в формате JSON")
            return text
        } finally {
            conn.disconnect()
        }
    }

    private suspend fun downloadToFile(url: String, dest: File, onProgress: (Float?) -> Unit) {
        val conn = openUpdateConnection(url, readTimeoutMs = 60000)
        try {
            val code = conn.responseCode
            if (code !in 200..299) throw IllegalStateException("Сервер обновлений ответил HTTP $code")
            val total = conn.contentLengthLong.takeIf { it > 0L }
            var downloaded = 0L
            var lastPercent = -1
            conn.inputStream.use { input ->
                FileOutputStream(dest).use { output ->
                    val buffer = ByteArray(256 * 1024)
                    while (true) {
                        currentCoroutineContext().ensureActive()
                        val read = input.read(buffer)
                        if (read < 0) break
                        output.write(buffer, 0, read)
                        downloaded += read
                        if (total != null) {
                            val progress = (downloaded.toFloat() / total).coerceIn(0f, 1f)
                            val percent = (progress * 100).toInt()
                            if (percent != lastPercent) {
                                lastPercent = percent
                                onProgress(progress)
                            }
                        }
                    }
                }
            }
        } finally {
            conn.disconnect()
        }
    }

    private fun inspectApk(file: File): Pair<Long, String> {
        val archive = app.packageManager.getPackageArchiveInfo(file.absolutePath, 0)
            ?: throw IllegalStateException("Файл не является корректным APK")
        if (archive.packageName != app.packageName) {
            throw IllegalStateException("APK принадлежит другому приложению")
        }
        val code = PackageInfoCompat.getLongVersionCode(archive)
        return code to (archive.versionName ?: code.toString())
    }

    private fun prepareUpdateFile(name: String): File {
        val dir = File(app.cacheDir, "updates")
        dir.mkdirs()
        dir.listFiles()?.forEach { it.delete() }
        return File(dir, name)
    }

    private fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read < 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { String.format(Locale.US, "%02x", it) }
    }

    private fun openUpdateConnection(url: String, readTimeoutMs: Int): HttpURLConnection {
        val conn = URL(url).openConnection() as HttpURLConnection
        conn.connectTimeout = 15000
        conn.readTimeout = readTimeoutMs
        conn.instanceFollowRedirects = true
        conn.setRequestProperty("User-Agent", "HappM3/${BuildConfig.VERSION_NAME}")
        conn.setRequestProperty("Accept", "*/*")
        conn.setRequestProperty("Cache-Control", "no-cache")
        return conn
    }

    private fun currentVersionCode(): Long = BuildConfig.VERSION_CODE.toLong()

    private fun updateSettings(transform: (AppSettings) -> AppSettings) {
        val updated = transform(_settings.value)
        if (updated != _settings.value) {
            _settings.value = updated
            Prefs.saveSettings(app, updated)
        }
    }

    private fun fetchUrl(url: String): String {
        val conn = URL(url).openConnection() as HttpURLConnection
        try {
            conn.connectTimeout = 15000
            conn.readTimeout = 20000
            conn.instanceFollowRedirects = true
            conn.setRequestProperty("User-Agent", "HappM3/${BuildConfig.VERSION_NAME}")
            conn.setRequestProperty("Accept", "*/*")
            val code = conn.responseCode
            if (code !in 200..299) throw IllegalStateException("HTTP $code")
            return conn.inputStream.use { it.readBytes().toString(Charsets.UTF_8) }
        } finally {
            conn.disconnect()
        }
    }

    private fun emit(message: String) {
        _events.tryEmit(message)
    }

    companion object {
        private const val PING_URL = "https://www.gstatic.com/generate_204"
        private const val PING_CONCURRENCY = 2
        private const val AUTO_CHECK_THROTTLE_MS = 60_000L
        private const val SUBSCRIPTION_REFRESH_THROTTLE_MS = 5 * 60_000L
        private const val BACKGROUND_FILE = "app_background.jpg"
        private const val GLASS_BACKGROUND_FILE = "app_background_glass.jpg"
        private const val MAX_BACKGROUND_DIM = 1600
        const val PING_PENDING = -2L
    }
}
