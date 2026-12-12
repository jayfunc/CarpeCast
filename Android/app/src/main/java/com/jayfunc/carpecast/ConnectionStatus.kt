package com.jayfunc.carpecast

fun isConnectionAlive(lastSeenMs: Long?, nowMs: Long, timeoutMs: Long): Boolean {
    if (lastSeenMs == null || nowMs < lastSeenMs) {
        return false
    }
    return nowMs - lastSeenMs <= timeoutMs
}

fun shouldResyncTarget(
    lastSeenMs: Long?,
    lastAttemptMs: Long,
    nowMs: Long,
    silenceMs: Long = 8_000L,
    retryMs: Long = 8_000L,
): Boolean {
    if (nowMs - lastAttemptMs < retryMs) {
        return false
    }
    return lastSeenMs == null || nowMs - lastSeenMs > silenceMs
}
