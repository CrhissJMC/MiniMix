package com.crhissjmc.minimixer

import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.X509EncodedKeySpec
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

private fun ByteArray.hex() = joinToString("") { "%02x".format(it) }

private fun hmac(key: ByteArray, data: ByteArray): ByteArray =
    Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key, "HmacSHA256")); doFinal(data) }

fun hmacHex(key: String, text: String) = hmac(key.toByteArray(), text.toByteArray()).hex()

fun sameText(a: String, b: String) = MessageDigest.isEqual(a.toByteArray(), b.toByteArray())

/** Lado del celular del acuerdo de clave (ver Pairing.cs). */
class PairingExchange {
    private val pair = KeyPairGenerator.getInstance("EC").run { initialize(ECGenParameterSpec("secp256r1")); generateKeyPair() }
    val publicKey: ByteArray = pair.public.encoded

    /** @return número a comparar en las dos pantallas y clave de este celular */
    fun complete(serverKey: ByteArray, commitment: String): Pair<String, String> {
        require(sameText(MessageDigest.getInstance("SHA-256").digest(serverKey).hex(), commitment)) { "clave distinta de la anunciada" }
        val server = KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(serverKey)) as ECPublicKey
        val secret = KeyAgreement.getInstance("ECDH").run { init(pair.private); doPhase(server, true); generateSecret() }
        val transcript = serverKey + publicKey
        val c = hmac(secret, "minimixer code".toByteArray() + transcript)
        val number = (c[0].toLong() and 255 shl 24) or (c[1].toLong() and 255 shl 16) or (c[2].toLong() and 255 shl 8) or (c[3].toLong() and 255)
        return "%06d".format(number % 1_000_000) to hmac(secret, "minimixer key".toByteArray() + transcript).hex()
    }
}
