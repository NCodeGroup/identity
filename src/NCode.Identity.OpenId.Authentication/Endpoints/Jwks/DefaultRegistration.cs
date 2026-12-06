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
            // The endpoint publishes each key via its ISecretKeyTypeDescriptor (the single extensibility seam),
            // resolved from the ISecretKeyTypeCatalog registered by AddSecretsLibrary. Applications add support for
            // additional secret key types by registering a descriptor — no JWKS-specific wiring.
            // See NCodeGroup/Jose ADR-1560: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md
            builder.AddEndpoint<DefaultJwksEndpointHandler>();
        }
    }
}
