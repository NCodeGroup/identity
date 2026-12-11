// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.Registration.AspNetCore;

namespace NCode.Identity.OpenId.Authentication.Endpoints.Jwks;

/// <summary>
/// Provides extension methods to configure services and handlers for the OpenId <c>JSON Web Key Set (JWKS)</c> endpoint.
/// </summary>
internal static class DefaultRegistration
{
    extension(IEndpointGroupBuilder builder)
    {
        /// <summary>
        /// Configures services and handlers for the OpenId <c>JSON Web Key Set (JWKS)</c> endpoint.
        /// </summary>
        public void AddJwksEndpoint()
        {
            // The endpoint publishes each key through its key type's IJsonWebKeyProjection (NCode.Jose's JSON Web Key
            // seam), resolved from the IJsonWebKeyProjectionCatalog that AddJoseLibrary registers. A key type an
            // application registers with a projection is published with no JWKS-specific wiring.
            // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
            builder.AddEndpoint<DefaultJwksEndpointHandler>();
        }
    }
}
