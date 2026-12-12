package com.jayfunc.carpecast

fun isConnectionAlive(lastSeenMs: Long?, nowMs: Long, timeoutMs: Long): Boolean {
    if (lastSeenMs == null || nowMs < lastSeenMs) {
        return false
    }
    return nowMs - lastSeenMs <= timeoutMs
}
