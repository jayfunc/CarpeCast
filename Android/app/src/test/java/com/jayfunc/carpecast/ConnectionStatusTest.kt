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

    @Test
    fun resyncWhenTargetWasNeverSeen() {
        assertTrue(
            shouldResyncTarget(
                lastSeenMs = null,
                lastAttemptMs = 0,
                nowMs = 20_000,
                silenceMs = 8_000,
                retryMs = 8_000
            )
        )
    }

    @Test
    fun noResyncWhileAnnouncementsAreFresh() {
        assertFalse(
            shouldResyncTarget(
                lastSeenMs = 18_000,
                lastAttemptMs = 0,
                nowMs = 20_000,
                silenceMs = 8_000,
                retryMs = 8_000
            )
        )
    }

    @Test
    fun resyncAfterSilence() {
        assertTrue(
            shouldResyncTarget(
                lastSeenMs = 5_000,
                lastAttemptMs = 0,
                nowMs = 20_000,
                silenceMs = 8_000,
                retryMs = 8_000
            )
        )
    }

    @Test
    fun resyncIsThrottled() {
        assertFalse(
            shouldResyncTarget(
                lastSeenMs = 0,
                lastAttemptMs = 15_000,
                nowMs = 20_000,
                silenceMs = 8_000,
                retryMs = 8_000
            )
        )
    }

    @Test
    fun throttledResyncRetriesLater() {
        assertTrue(
            shouldResyncTarget(
                lastSeenMs = 0,
                lastAttemptMs = 10_000,
                nowMs = 20_000,
                silenceMs = 8_000,
                retryMs = 8_000
            )
        )
    }
}
