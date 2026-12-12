package com.jayfunc.carpecast

data class MediaSessionCandidate(
    val packageName: String,
    val isPlaying: Boolean,
    val lastPositionUpdateTime: Long,
)

/**
 * Picks the session that best represents what the user is currently listening to.
 *
 * Playing sessions always beat paused ones. Within the same group, the most
 * recently updated session wins; ties are ordered by package name for
 * deterministic behavior.
 */
fun selectActiveSession(candidates: List<MediaSessionCandidate>): MediaSessionCandidate? {
    if (candidates.isEmpty()) {
        return null
    }

    val playing = candidates.filter { it.isPlaying }
    val pool = if (playing.isNotEmpty()) playing else candidates

    return pool.sortedWith(
        compareByDescending<MediaSessionCandidate> { it.lastPositionUpdateTime }
            .thenBy { it.packageName }
    ).first()
}
