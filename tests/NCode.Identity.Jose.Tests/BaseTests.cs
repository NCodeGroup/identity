// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.Jose.Tests;

public class BaseTests : IAsyncDisposable
{
    private MockRepository MockRepository { get; } = new(MockBehavior.Strict);

    internal static ISecretKeyMaterialProtector SecretKeyMaterialProtector { get; } =
        new DefaultSecretKeyMaterialProtector();

    protected static ISecretKeyFactory SecretKeyFactory { get; } =
        new DefaultSecretKeyFactory(SecretKeyMaterialProtector, new DefaultEccCurveCatalog([]));

    public async ValueTask DisposeAsync()
    {
        await DisposeAsyncCore();
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    [SuppressMessage(
        "Style",
        "VSTHRD200:Use \"Async\" suffix for async methods",
        Justification = "That isn't the recommended MS pattern."
    )]
    protected virtual ValueTask DisposeAsyncCore()
    {
        return ValueTask.CompletedTask;
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        MockRepository.Verify();
    }

    protected Mock<T> CreateStrictMock<T>(params object[] args)
        where T : class => MockRepository.Create<T>(args);

    protected Mock<T> CreateLooseMock<T>(params object[] args)
        where T : class => MockRepository.Create<T>(MockBehavior.Loose, args);

    protected Mock<T> CreatePartialMock<T>(params object[] args)
        where T : class
    {
        var mock = CreateLooseMock<T>(args);
        mock.CallBase = true;
        return mock;
    }
}
