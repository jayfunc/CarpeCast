package com.jayfunc.carpecast

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ConnectionStatusTest {
    @Test
    fun missingLastSeenIsOffline() {
        assertFalse(isConnectionAlive(lastSeenMs = null, nowMs = 1_000, timeoutMs = 1_000))
    }

    @Test
    fun freshLastSeenIsOnline() {
        assertTrue(isConnectionAlive(lastSeenMs = 500, nowMs = 1_000, timeoutMs = 1_000))
    }

    @Test
    fun exactTimeoutIsStillOnline() {
        assertTrue(isConnectionAlive(lastSeenMs = 0, nowMs = 1_000, timeoutMs = 1_000))
    }

    @Test
    fun olderThanTimeoutIsOffline() {
        assertFalse(isConnectionAlive(lastSeenMs = 0, nowMs = 1_001, timeoutMs = 1_000))
    }

    @Test
    fun futureTimestampIsOffline() {
        assertFalse(isConnectionAlive(lastSeenMs = 2_000, nowMs = 1_000, timeoutMs = 1_000))
    }
}
