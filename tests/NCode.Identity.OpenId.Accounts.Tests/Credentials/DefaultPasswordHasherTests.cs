// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using NCode.Buffers;

namespace NCode.Identity.OpenId.Accounts.Credentials;

public sealed class DefaultPasswordHasherTests
{
    private const string ComposedPassword = "caf\u00E9 correct horse battery";
    private const string DecomposedPassword = "cafe\u0301 correct horse battery";

    private const string Base64UrlAlphabet =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    private static byte[] PasswordBytes { get; } = "correct horse battery staple"u8.ToArray();
    private static byte[] ComposedBytes { get; } = "caf\u00E9 correct horse battery"u8.ToArray();
    private static byte[] DecomposedBytes { get; } = "cafe\u0301 correct horse battery"u8.ToArray();
    private static byte[] WrongDecomposedBytes { get; } =
        "cafe\u0301 wrong horse battery"u8.ToArray();

    private static DefaultPasswordHasher CreateHasher(int iterations = 1000) =>
        new(Options.Create(new PasswordHasherOptions { Iterations = iterations }));

    private static string HashSubmittedForm(string password, int iterations)
    {
        byte[] salt = "0123456789abcdef"u8.ToArray();
        var passwordBytes = SecureEncoding.UTF8.GetBytes(password);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            passwordBytes,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            32
        );

        var iterationsText = iterations.ToString(CultureInfo.InvariantCulture);
        var saltText = BinaryTextEncoding.EncodeToString(salt, BinaryTextFormat.Base64UrlStrict);
        var keyText = BinaryTextEncoding.EncodeToString(key, BinaryTextFormat.Base64UrlStrict);
        return string.Concat("$ncode-pbkdf2-sha256$", iterationsText, "$", saltText, "$", keyText);
    }

    private static string HashWithSalt(byte[] password, byte[] salt, int iterations)
    {
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            32
        );

        var iterationsText = iterations.ToString(CultureInfo.InvariantCulture);
        var saltText = BinaryTextEncoding.EncodeToString(salt, BinaryTextFormat.Base64UrlStrict);
        var keyText = BinaryTextEncoding.EncodeToString(key, BinaryTextFormat.Base64UrlStrict);
        return string.Concat("$ncode-pbkdf2-sha256$", iterationsText, "$", saltText, "$", keyText);
    }

    #region DummyPasswordHash Property Tests

    [Fact]
    public void DummyPasswordHash_HasTheCurrentIterations()
    {
        var hasher = CreateHasher();

        Assert.StartsWith("$ncode-pbkdf2-sha256$1000$", hasher.DummyPasswordHash);
    }

    [Fact]
    public void DummyPasswordHash_DiffersBetweenHashers()
    {
        var first = CreateHasher();
        var second = CreateHasher();

        Assert.NotEqual(first.DummyPasswordHash, second.DummyPasswordHash);
    }

    #endregion

    #region HashPassword Tests

    [Fact]
    public void HashPassword_WritesTheSchemeAndTheIterations()
    {
        var hasher = CreateHasher();

        var hash = hasher.HashPassword(PasswordBytes);

        Assert.StartsWith("$ncode-pbkdf2-sha256$1000$", hash);
    }

    #endregion

    #region VerifyHashedPassword Tests

    [Fact]
    public void VerifyHashedPassword_WhenThePasswordMatches_Succeeds()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(PasswordBytes);

        var result = hasher.VerifyHashedPassword(hash, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenThePasswordIsWrong_Fails()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(PasswordBytes);

        var result = hasher.VerifyHashedPassword(hash, "wrong horse battery staple"u8);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheHashHasFewerIterations_RequestsARehash()
    {
        var hash = CreateHasher(1000).HashPassword(PasswordBytes);
        var hasher = CreateHasher(2000);

        var result = hasher.VerifyHashedPassword(hash, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheHashIsMalformed_Fails()
    {
        var hasher = CreateHasher();

        var result = hasher.VerifyHashedPassword("not-a-password-hash", PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenGivenTheDummyHash_Fails()
    {
        var hasher = CreateHasher();
        var dummyHash = hasher.DummyPasswordHash;

        var result = hasher.VerifyHashedPassword(dummyHash, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheComposedFormIsSubmitted_VerifiesAHashOfTheDecomposedForm()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(DecomposedBytes);

        var result = hasher.VerifyHashedPassword(hash, ComposedBytes);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheDecomposedFormIsSubmitted_VerifiesAHashOfTheComposedForm()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(ComposedBytes);

        var result = hasher.VerifyHashedPassword(hash, DecomposedBytes);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenOnlyTheSubmittedFormMatches_RequestsARehash()
    {
        var hasher = CreateHasher(1000);
        var hash = HashSubmittedForm(DecomposedPassword, 1000);

        var result = hasher.VerifyHashedPassword(hash, DecomposedBytes);

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenAWrongPasswordIsNotInNfc_Fails()
    {
        var hasher = CreateHasher(1000);
        var hash = HashSubmittedForm(DecomposedPassword, 1000);

        var result = hasher.VerifyHashedPassword(hash, WrongDecomposedBytes);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenASubmittedFormHashIsComposed_Succeeds()
    {
        var hasher = CreateHasher(1000);
        var hash = HashSubmittedForm(ComposedPassword, 1000);

        var result = hasher.VerifyHashedPassword(hash, ComposedBytes);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_WhenThePasswordIsNotUtf8_VerifiesTheBytesAsTheyAre()
    {
        byte[] password = [0xFF, 0xFE, 0x41];
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(password);

        var result = hasher.VerifyHashedPassword(hash, password);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_SaltLongerThanLimit_Failed()
    {
        var hasher = CreateHasher();
        var hash = HashWithSalt(PasswordBytes, new byte[257], 1000);

        var result = hasher.VerifyHashedPassword(hash, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_SaltAtLimit_Success()
    {
        var hasher = CreateHasher();
        var hash = HashWithSalt(PasswordBytes, new byte[256], 1000);

        var result = hasher.VerifyHashedPassword(hash, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_HashWithPadding_Failed()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(PasswordBytes);
        var control = hasher.VerifyHashedPassword(hash, PasswordBytes);
        var padded = hash + "=";

        var result = hasher.VerifyHashedPassword(padded, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Success, control);
        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_HashWithNonZeroTrailingBits_Failed()
    {
        var hasher = CreateHasher();
        var hash = hasher.HashPassword(PasswordBytes);
        var control = hasher.VerifyHashedPassword(hash, PasswordBytes);
        var lastIndex = Base64UrlAlphabet.IndexOf(hash[^1], StringComparison.Ordinal);
        var changed = Base64UrlAlphabet[lastIndex | 1];
        var trailingBits = string.Concat(hash.AsSpan(0, hash.Length - 1), changed.ToString());

        var result = hasher.VerifyHashedPassword(trailingBits, PasswordBytes);

        Assert.Equal(PasswordVerificationResult.Success, control);
        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    #endregion
}
