// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Jose.Secrets.KeyMaterial;

namespace NCode.Jose.Secrets;

public abstract class BaseTests : IDisposable
{
    private MockRepository MockRepository { get; } = new(MockBehavior.Strict);

    private protected DefaultSecretKeyMaterialProtector SecretKeyMaterialProtector { get; } = new();

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        SecretKeyMaterialProtector.Dispose();
        MockRepository.Verify();
    }

    protected Mock<T> CreateStrictMock<T>(params object[] args)
        where T : class => MockRepository.Create<T>(args);

    protected Mock<T> CreateLooseMock<T>(params object[] args)
        where T : class => MockRepository.Create<T>(MockBehavior.Loose, args);
}
