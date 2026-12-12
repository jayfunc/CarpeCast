package com.jayfunc.carpecast

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.SocketTimeoutException

object ControlClient {
    fun query(
        host: String,
        port: Int = 5004,
        timeoutMs: Int = 1500,
        attempts: Int = 3,
    ): ControlAck? {
        val address = try {
            InetAddress.getByName(host)
        } catch (e: Exception) {
            return null
        }

        val hello = buildControlHelloJson().toByteArray()
        DatagramSocket().use { socket ->
            socket.soTimeout = timeoutMs
            repeat(attempts) {
                try {
                    socket.send(DatagramPacket(hello, hello.size, address, port))
                    val buffer = ByteArray(4096)
                    val packet = DatagramPacket(buffer, buffer.size)
                    socket.receive(packet)
                    val parsed = parseControlMessage(
                        String(packet.data, 0, packet.length)
                    )
                    if (parsed is ControlParseResult.Ack) {
                        return parsed.ack
                    }
                } catch (e: SocketTimeoutException) {
                    // Retry; the peer may still be starting.
                } catch (e: Exception) {
                    // Ignore malformed/unreachable responses and retry.
                }
            }
        }
        return null
    }
}
