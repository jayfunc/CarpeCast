package com.jayfunc.carpecast

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress

class ControlClientTest {
    private val ackJson = buildControlAckJson(
        role = "receiver",
        deviceId = "6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31",
        name = "Test PC",
        deviceType = "Desktop",
        osVersion = "Windows 11",
        port = 51234,
        caps = listOf("chunkedArt"),
    )

    @Test
    fun returnsAckFromResponder() {
        DatagramSocket(0, InetAddress.getByName("127.0.0.1")).use { server ->
            val responder = Thread {
                val buffer = ByteArray(4096)
                val packet = DatagramPacket(buffer, buffer.size)
                server.receive(packet)
                val requested = String(packet.data, 0, packet.length)
                if (requested.contains("\"HELLO\"")) {
                    val reply = ackJson.toByteArray()
                    server.send(
                        DatagramPacket(reply, reply.size, packet.address, packet.port)
                    )
                }
            }
            responder.start()

            val ack = ControlClient.query(
                host = "127.0.0.1",
                port = server.localPort,
                timeoutMs = 1000,
                attempts = 1,
            )

            responder.join(1000)
            assertEquals("receiver", ack?.role)
            assertEquals("Test PC", ack?.name)
            assertEquals(51234, ack?.port)
            assertEquals("6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31", ack?.deviceId)
        }
    }

    @Test
    fun ignoresNonAckResponses() {
        DatagramSocket(0, InetAddress.getByName("127.0.0.1")).use { server ->
            val responder = Thread {
                val buffer = ByteArray(4096)
                val packet = DatagramPacket(buffer, buffer.size)
                server.receive(packet)
                val reply = "not json".toByteArray()
                server.send(DatagramPacket(reply, reply.size, packet.address, packet.port))
            }
            responder.start()

            val ack = ControlClient.query(
                host = "127.0.0.1",
                port = server.localPort,
                timeoutMs = 200,
                attempts = 1,
            )

            responder.join(1000)
            assertNull(ack)
        }
    }

    @Test
    fun returnsNullWhenNoResponder() {
        val port = DatagramSocket(0, InetAddress.getByName("127.0.0.1")).use {
            it.localPort
        }

        val ack = ControlClient.query(
            host = "127.0.0.1",
            port = port,
            timeoutMs = 100,
            attempts = 1,
        )

        assertNull(ack)
    }

    @Test
    fun returnsNullForUnresolvableHost() {
        val ack = ControlClient.query(
            host = "invalid host name",
            timeoutMs = 100,
            attempts = 1,
        )

        assertNull(ack)
    }
}
