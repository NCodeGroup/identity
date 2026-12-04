// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// Provides extension methods for <see cref="ISecretKeyTypeDescriptor"/>.
/// </summary>
// See ADR-1104.
[PublicAPI]
public static class SecretKeyTypeDescriptorExtensions
{
    /// <param name="descriptor">The <see cref="ISecretKeyTypeDescriptor"/> instance.</param>
    extension(ISecretKeyTypeDescriptor descriptor)
    {
        /// <summary>
        /// Imports the caller-supplied public key material and deserializes it into a <see cref="SecretKey"/>.
        /// </summary>
        /// <param name="metadata">The <see cref="KeyMetadata"/> for the secret key.</param>
        /// <param name="parameters">The caller-supplied material to import.</param>
        /// <returns>The deserialized public <see cref="SecretKey"/>.</returns>
        /// <exception cref="ArgumentNullException">The descriptor is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// The material is malformed, carries a private key, does not match the key type, or is in a format outside
        /// <see cref="ISecretKeyTypeDescriptor.PublicKeyImportFormats"/>.
        /// </exception>
        /// <exception cref="NotSupportedException">
        /// The key type imports no public key material.
        /// </exception>
        // See ADR-1104.
        public SecretKey ImportPublicKey(KeyMetadata metadata, SecretKeyImportParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(descriptor);

            using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(isSensitive: false);
            IBufferWriter<byte> keyMaterialWriter = keyMaterial;
            var imported = descriptor.ImportPublicKeyMaterial(parameters, ref keyMaterialWriter);
            return descriptor.DeserializeKeyMaterial(
                metadata,
                imported.SecretEncoding,
                keyMaterial.WrittenSpan
            );
        }
    }
}
