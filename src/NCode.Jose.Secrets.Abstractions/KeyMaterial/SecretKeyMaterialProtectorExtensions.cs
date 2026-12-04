// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using JetBrains.Annotations;
using NCode.Buffers;

namespace NCode.Identity.Secrets.KeyMaterial;

/// <summary>
/// Provides extension methods for <see cref="ISecretKeyMaterialProtector"/>.
/// </summary>
// See ADR-1540.
[PublicAPI]
public static class SecretKeyMaterialProtectorExtensions
{
    /// <param name="protector">The <see cref="ISecretKeyMaterialProtector"/> instance.</param>
    extension(ISecretKeyMaterialProtector protector)
    {
        /// <summary>
        /// Protects the plaintext and returns its protected form. The protected form is not secret, so it is
        /// array-backed memory.
        /// </summary>
        /// <param name="plaintext">The plaintext to protect.</param>
        /// <returns>The protected form of the plaintext.</returns>
        /// <exception cref="ArgumentNullException">The protector is <c>null</c>.</exception>
        public ReadOnlyMemory<byte> Protect(ReadOnlySpan<byte> plaintext)
        {
            ArgumentNullException.ThrowIfNull(protector);

            var protectedLength = protector.GetProtectedLength(plaintext.Length);
            var writer = BufferFactory.CreateArrayBufferWriter(protectedLength);
            var destination = writer.GetSpan(protectedLength);
            var bytesWritten = protector.Protect(plaintext, destination);
            writer.Advance(bytesWritten);
            return writer.WrittenMemory;
        }

        /// <summary>
        /// Unprotects the protected data into a sensitive lease and returns the lease. The plaintext is valid until the
        /// lease is disposed, which zeroes it.
        /// </summary>
        /// <param name="protectedData">The protected data to unprotect.</param>
        /// <param name="plaintext">The plaintext, valid until the returned lease is disposed.</param>
        /// <returns>The lease that owns the plaintext.</returns>
        /// <exception cref="ArgumentNullException">The protector is <c>null</c>.</exception>
        /// <exception cref="CryptographicException">The protected data does not authenticate.</exception>
        public IDisposable RentUnprotected(
            ReadOnlySpan<byte> protectedData,
            out ReadOnlySpan<byte> plaintext
        )
        {
            ArgumentNullException.ThrowIfNull(protector);

            var plaintextLength = protector.GetPlaintextLength(protectedData.Length);
            var lease = BufferFactory.Rent(
                plaintextLength,
                isSensitive: true,
                out Span<byte> buffer
            );
            try
            {
                var bytesWritten = protector.Unprotect(protectedData, buffer);
                plaintext = buffer[..bytesWritten];
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Unprotects the protected data and writes its plaintext to the destination writer.
        /// </summary>
        /// <param name="protectedData">The protected data to unprotect.</param>
        /// <param name="destination">The writer that receives the plaintext.</param>
        /// <typeparam name="TWriter">The type of the writer.</typeparam>
        /// <exception cref="ArgumentNullException">The protector is <c>null</c>.</exception>
        /// <exception cref="CryptographicException">The protected data does not authenticate.</exception>
        public void Unprotect<TWriter>(ReadOnlySpan<byte> protectedData, ref TWriter destination)
            where TWriter : IBufferWriter<byte>, allows ref struct
        {
            ArgumentNullException.ThrowIfNull(protector);

            var plaintextLength = protector.GetPlaintextLength(protectedData.Length);
            var span = destination.GetSpan(plaintextLength);
            var bytesWritten = protector.Unprotect(protectedData, span);
            destination.Advance(bytesWritten);
        }

        /// <summary>
        /// Unprotects asymmetric key material that is <c>PKCS#8</c> encoded and imports it into a new algorithm
        /// instance.
        /// </summary>
        /// <param name="protectedPkcs8PrivateKey">The protected asymmetric key material that is <c>PKCS#8</c>
        /// encoded.</param>
        /// <param name="algorithmFactory">Factory method that can be used to create <typeparamref name="T"/>
        /// instances.</param>
        /// <typeparam name="T">The type of the <see cref="AsymmetricAlgorithm"/>.</typeparam>
        /// <returns>The newly created asymmetric key initialized with its corresponding key material.</returns>
        /// <exception cref="ArgumentNullException">The protector is <c>null</c>.</exception>
        /// <exception cref="CryptographicException">The protected data does not authenticate.</exception>
        public T UnprotectPkcs8PrivateKey<T>(
            ReadOnlySpan<byte> protectedPkcs8PrivateKey,
            Func<T> algorithmFactory
        )
            where T : AsymmetricAlgorithm
        {
            ArgumentNullException.ThrowIfNull(protector);

            using var lease = protector.RentUnprotected(
                protectedPkcs8PrivateKey,
                out var pkcs8PrivateKey
            );

            var algorithm = algorithmFactory();
            try
            {
                algorithm.ImportPkcs8PrivateKey(pkcs8PrivateKey, out var bytesRead);
                Debug.Assert(bytesRead == pkcs8PrivateKey.Length);
            }
            catch
            {
                algorithm.Dispose();
                throw;
            }

            return algorithm;
        }
    }
}
