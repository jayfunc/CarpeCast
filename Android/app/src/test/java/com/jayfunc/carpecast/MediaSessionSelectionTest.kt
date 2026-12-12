package com.jayfunc.carpecast

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class MediaSessionSelectionTest {
    @Test
    fun emptySelectionReturnsNull() {
        assertNull(selectActiveSession(emptyList()))
    }

    @Test
    fun singleCandidateIsSelected() {
        val candidate = MediaSessionCandidate("com.example.player", true, 100)

        assertEquals(candidate, selectActiveSession(listOf(candidate)))
    }

    @Test
    fun playingBeatsPausedEvenWhenPausedIsNewer() {
        val paused = MediaSessionCandidate("com.example.paused", false, 200)
        val playing = MediaSessionCandidate("com.example.playing", true, 100)

        assertEquals(playing, selectActiveSession(listOf(paused, playing)))
    }

    @Test
    fun mostRecentlyUpdatedPlayingWins() {
        val older = MediaSessionCandidate("com.example.older", true, 100)
        val newer = MediaSessionCandidate("com.example.newer", true, 200)

        assertEquals(newer, selectActiveSession(listOf(older, newer)))
    }

    @Test
    fun allPausedUsesMostRecentlyUpdated() {
        val older = MediaSessionCandidate("com.example.older", false, 100)
        val newer = MediaSessionCandidate("com.example.newer", false, 200)

        assertEquals(newer, selectActiveSession(listOf(older, newer)))
    }

    @Test
    fun equalTimestampsAreOrderedByPackageName() {
        val alpha = MediaSessionCandidate("com.example.alpha", true, 100)
        val beta = MediaSessionCandidate("com.example.beta", true, 100)

        assertEquals(alpha, selectActiveSession(listOf(beta, alpha)))
        assertEquals(alpha, selectActiveSession(listOf(alpha, beta)))
    }
}
