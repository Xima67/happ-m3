package com.happm3.vpn.vpn

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

enum class VpnStatus { DISCONNECTED, CONNECTING, CONNECTED, DISCONNECTING }

data class VpnUiState(
    val status: VpnStatus = VpnStatus.DISCONNECTED,
    val activeProfileId: String? = null,
    val connectedAt: Long = 0L,
    val error: String? = null
)

data class TrafficStats(
    val uplink: Long = 0L,
    val downlink: Long = 0L
)

object VpnState {
    private val _state = MutableStateFlow(VpnUiState())
    val state: StateFlow<VpnUiState> = _state.asStateFlow()

    private val _traffic = MutableStateFlow(TrafficStats())
    val traffic: StateFlow<TrafficStats> = _traffic.asStateFlow()

    fun setState(value: VpnUiState) {
        _state.value = value
    }

    fun update(transform: (VpnUiState) -> VpnUiState) {
        _state.value = transform(_state.value)
    }

    fun setTraffic(value: TrafficStats) {
        _traffic.value = value
    }

    fun addTraffic(uplink: Long, downlink: Long) {
        val cur = _traffic.value
        _traffic.value = TrafficStats(cur.uplink + uplink, cur.downlink + downlink)
    }

    fun resetTraffic() {
        _traffic.value = TrafficStats()
    }

    fun clearError() {
        _state.value = _state.value.copy(error = null)
    }
}
