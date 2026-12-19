package com.happm3.vpn.vpn

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.net.VpnService
import android.os.Build
import android.os.ParcelFileDescriptor
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat
import com.happm3.vpn.MainActivity
import com.happm3.vpn.R
import com.happm3.vpn.core.Prefs
import com.happm3.vpn.core.XrayConfig
import go.Seq
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import libv2ray.CoreCallbackHandler
import libv2ray.CoreController
import libv2ray.Libv2ray
import java.util.concurrent.Executors

class HappVpnService : VpnService() {

    private val executor = Executors.newSingleThreadExecutor()
    private val scope = CoroutineScope(SupervisorJob() + executor.asCoroutineDispatcher())

    private var controller: CoreController? = null
    private var tunInterface: ParcelFileDescriptor? = null
    private var statsJob: Job? = null
    private var activeProfileId: String? = null
    private var coreEnvReady = false

    private val callback = object : CoreCallbackHandler {
        override fun startup(): Long {
            Log.i(TAG, "Xray core started")
            return 0
        }

        override fun shutdown(): Long {
            Log.i(TAG, "Xray core stopped")
            return 0
        }

        override fun onEmitStatus(code: Long, msg: String?): Long {
            Log.i(TAG, "Xray status [$code]: $msg")
            return 0
        }
    }

    override fun onCreate() {
        super.onCreate()
        createChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_CONNECT -> {
                val profileId = intent.getStringExtra(EXTRA_PROFILE_ID)
                if (profileId.isNullOrEmpty()) {
                    stopSelf()
                } else {
                    connect(profileId)
                }
            }
            ACTION_DISCONNECT -> disconnect()
            else -> if (VpnState.state.value.status == VpnStatus.DISCONNECTED) stopSelf()
        }
        return START_NOT_STICKY
    }

    override fun onRevoke() {
        disconnect()
    }

    override fun onDestroy() {
        statsJob?.cancel()
        scope.cancel()
        try {
            executor.execute { cleanupCore() }
            executor.shutdown()
        } catch (t: Throwable) {
            Log.w(TAG, "Executor shutdown failed", t)
            cleanupCore()
        }
        val s = VpnState.state.value
        if (s.status != VpnStatus.DISCONNECTED) {
            VpnState.setState(VpnUiState(error = s.error))
        }
        super.onDestroy()
    }

    private fun connect(profileId: String) {
        val status = VpnState.state.value.status
        if (status == VpnStatus.CONNECTING || status == VpnStatus.CONNECTED || status == VpnStatus.DISCONNECTING) {
            return
        }
        startAsForeground(buildNotification("Подключение…"))

        activeProfileId = profileId
        VpnState.setState(VpnUiState(status = VpnStatus.CONNECTING, activeProfileId = profileId))

        scope.launch {
            try {
                ensureCoreEnv()
                val profiles = Prefs.loadProfiles(applicationContext)
                val settings = Prefs.loadSettings(applicationContext)
                val profile = profiles.firstOrNull { it.id == profileId }
                    ?: throw IllegalStateException("Сервер не найден")
                val mtu = settings.mtu.coerceIn(576, 9000)

                val builder = Builder()
                    .setSession("Happ M3")
                    .setMtu(mtu)
                    .addAddress("10.10.10.1", 30)
                    .addRoute("0.0.0.0", 0)
                    .addDnsServer("1.1.1.1")
                    .addDnsServer("8.8.8.8")
                try {
                    builder.addDisallowedApplication(packageName)
                } catch (e: PackageManager.NameNotFoundException) {
                    Log.w(TAG, "addDisallowedApplication failed", e)
                }

                val fd = builder.establish()
                    ?: throw IllegalStateException("Не удалось установить VPN-соединение: нет разрешения")
                tunInterface = fd

                val config = XrayConfig.buildVpnConfig(profile.outboundJson, mtu)
                val newController = Libv2ray.newCoreController(callback)
                controller = newController
                newController.startLoop(config, fd.fd)

                VpnState.setState(
                    VpnUiState(
                        status = VpnStatus.CONNECTED,
                        activeProfileId = profileId,
                        connectedAt = System.currentTimeMillis()
                    )
                )
                VpnState.resetTraffic()
                updateNotification(buildNotification("Подключено"))
                startStatsPolling(newController)
            } catch (t: Throwable) {
                Log.e(TAG, "Connect failed", t)
                cleanupCore()
                activeProfileId = null
                VpnState.setState(VpnUiState(error = friendlyError(t)))
                stopForegroundCompat()
                stopSelf()
            }
        }
    }

    private fun ensureCoreEnv() {
        if (coreEnvReady) return
        Seq.setContext(applicationContext)
        Libv2ray.initCoreEnv(filesDir.absolutePath, "")
        coreEnvReady = true
    }

    private fun disconnect() {
        val status = VpnState.state.value.status
        if (status == VpnStatus.DISCONNECTED || status == VpnStatus.DISCONNECTING) {
            if (status == VpnStatus.DISCONNECTED) stopSelf()
            return
        }
        VpnState.update { it.copy(status = VpnStatus.DISCONNECTING, error = null) }
        scope.launch {
            statsJob?.cancel()
            statsJob = null
            cleanupCore()
            activeProfileId = null
            VpnState.setState(VpnUiState())
            stopForegroundCompat()
            stopSelf()
        }
    }

    private fun cleanupCore() {
        val c = controller
        controller = null
        if (c != null) {
            try {
                c.stopLoop()
            } catch (t: Throwable) {
                Log.w(TAG, "stopLoop failed", t)
            }
        }
        closeTun()
    }

    private fun closeTun() {
        val fd = tunInterface
        tunInterface = null
        if (fd != null) {
            try {
                fd.close()
            } catch (t: Throwable) {
                Log.w(TAG, "close tun failed", t)
            }
        }
    }

    private fun startStatsPolling(c: CoreController) {
        statsJob?.cancel()
        statsJob = scope.launch {
            while (isActive) {
                delay(STATS_POLL_INTERVAL_MS)
                try {
                    val raw = c.queryAllOutboundTrafficStats()
                    if (!raw.isNullOrEmpty()) {
                        var up = 0L
                        var down = 0L
                        raw.split(';').forEach { entry ->
                            if (entry.isEmpty()) return@forEach
                            val parts = entry.split(',')
                            if (parts.size == 3 && parts[0] == XrayConfig.PROXY_TAG) {
                                val value = parts[2].toLongOrNull() ?: 0L
                                when (parts[1]) {
                                    "uplink" -> up += value
                                    "downlink" -> down += value
                                }
                            }
                        }
                        if (up > 0 || down > 0) VpnState.addTraffic(up, down)
                    }
                } catch (t: Throwable) {
                    Log.w(TAG, "Stats query failed", t)
                }
            }
        }
    }

    private fun friendlyError(t: Throwable): String {
        val msg = t.message.orEmpty().trim()
        val full = if (msg.isBlank()) "Не удалось подключиться" else "Ошибка подключения: $msg"
        return full.take(400)
    }

    private fun startAsForeground(notification: Notification) {
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(NOTIF_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIF_ID, notification)
        }
    }

    private fun updateNotification(notification: Notification) {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        nm.notify(NOTIF_ID, notification)
    }

    private fun stopForegroundCompat() {
        stopForeground(STOP_FOREGROUND_REMOVE)
    }

    private fun buildNotification(text: String): Notification {
        val contentIntent = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val disconnectIntent = PendingIntent.getService(
            this,
            1,
            Intent(this, HappVpnService::class.java).setAction(ACTION_DISCONNECT),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_stat_vpn)
            .setContentTitle("Happ M3")
            .setContentText(text)
            .setContentIntent(contentIntent)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .addAction(0, "Отключить", disconnectIntent)
            .build()
    }

    private fun createChannel() {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        val channel = NotificationChannel(CHANNEL_ID, "VPN", NotificationManager.IMPORTANCE_LOW).apply {
            description = "Состояние VPN-подключения"
            setShowBadge(false)
        }
        nm.createNotificationChannel(channel)
    }

    companion object {
        private const val TAG = "HappVpnService"
        private const val CHANNEL_ID = "vpn_status"
        private const val NOTIF_ID = 1001
        private const val STATS_POLL_INTERVAL_MS = 2_000L
        const val ACTION_CONNECT = "com.happm3.vpn.action.CONNECT"
        const val ACTION_DISCONNECT = "com.happm3.vpn.action.DISCONNECT"
        const val EXTRA_PROFILE_ID = "profile_id"

        fun start(context: Context, profileId: String) {
            val intent = Intent(context, HappVpnService::class.java).apply {
                action = ACTION_CONNECT
                putExtra(EXTRA_PROFILE_ID, profileId)
            }
            ContextCompat.startForegroundService(context, intent)
        }

        fun stop(context: Context) {
            val intent = Intent(context, HappVpnService::class.java).apply {
                action = ACTION_DISCONNECT
            }
            context.startService(intent)
        }
    }
}
