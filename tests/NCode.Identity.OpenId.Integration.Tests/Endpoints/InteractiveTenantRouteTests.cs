// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Json;
using NCode.Identity.OpenId.Accounts.DataContracts;
using NCode.Identity.OpenId.Authentication.Interactive;
using NCode.Identity.OpenId.Connections;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.Persistence.Stores;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

/// <summary>
/// Proves that the interactive login, consent, and account surface is served beneath the tenant route, like the
/// protocol endpoints: under the path strategy each tenant's surface lives beneath its own path, its
/// redirects stay beneath that path, and its session cookie is scoped to it so tenants sharing an origin keep separate
/// sessions.
/// </summary>
// See ADR-1193.
public class InteractiveTenantRouteTests
{
    private const string UserName = "alice";
    private const string LocalConnectionId = "local-connection";
    private const string Password = "alice-password";
    private const string SessionCookieName = InteractiveLogin.SessionCookieName;
    private const string AntiforgeryRequestCookieName = "__Host-XSRF-TOKEN";
    private const string AntiforgeryFieldName = "__RequestVerificationToken";
    private const string AntiforgeryCookiePrefix = "__Host-NCode.Identity.Antiforgery";

    private static IReadOnlyDictionary<string, object> NoSettings { get; } =
        new Dictionary<string, object>();

    private static string AcmeSessionCookieName { get; } =
        $"{SessionCookieName}.{BinaryTextEncoding.EncodeToString(SHA256.HashData(SecureEncoding.UTF8.GetBytes("/acme")), BinaryTextFormat.Base64UrlStrict)}";

    private const string BundleIndexHtml =
        "<!doctype html><html><head><script type=\"module\" src=\"./assets/app.js\"></script></head>"
        + "<body><div id=\"root\"></div></body></html>";

    private const string BundleIndexHtmlWithIcons =
        "<!doctype html><html><head>"
        + "<link rel=\"icon\" href=\"./assets/favicon-ab12.ico\" sizes=\"32x32\" />"
        + "<link rel=\"apple-touch-icon\" href=\"./assets/apple-touch-icon-ab12.png\" />"
        + "<script type=\"module\" src=\"./assets/app.js\"></script></head>"
        + "<body><div id=\"root\"></div></body></html>";

    private const string BundleScript = "console.log('app');";

    private static ConfiguredHostApplicationFactory CreatePathFactory(
        string? bundleRootPath = null
    ) =>
        new(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolution:StrategyCode"] = OpenIdConstants
                    .TenantStrategyCodes
                    .DynamicByPath,
                ["OpenId:TenantResolution:DynamicByPath:IssuerTemplate"] =
                    "http://localhost/{tenantId}",
                ["InteractiveAuthentication:BundleRootPath"] = bundleRootPath,
            }
        );

    private static DirectoryInfo CreateBundle(string indexHtml = BundleIndexHtml)
    {
        var bundleRoot = Directory.CreateTempSubdirectory("bundle-");
        File.WriteAllText(
            Path.Combine(bundleRoot.FullName, "index.html"),
            indexHtml,
            SecureEncoding.UTF8
        );
        var assets = bundleRoot.CreateSubdirectory("assets");
        File.WriteAllText(
            Path.Combine(assets.FullName, "app.js"),
            BundleScript,
            SecureEncoding.UTF8
        );
        return bundleRoot;
    }

    private static HttpClient CreateClient(HostApplicationFactory factory) =>
        factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            }
        );

    #region Routing Tests

    [Fact]
    public async Task GetLogin_WhenTenantIsSelectedByPath_IsServedBeneathTheTenantRoute()
    {
        using var factory = CreatePathFactory();
        await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/acme/account/login?ReturnUrl=%2Facme%2Ffoo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        // The form posts relative to the page, so it reaches the login endpoint of the tenant that served it.
        Assert.Contains("method=\"post\" action=\"login\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLogin_WhenTenantIsSelectedByPath_IsNotServedAtTheRoot()
    {
        using var factory = CreatePathFactory();
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/account/login");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetAccount_WhenAnonymousUnderAPathTenant_RedirectsToThatTenantsLoginPage()
    {
        using var factory = CreatePathFactory();
        await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/acme/account");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(
            "/acme/account/login?ReturnUrl=%2Facme%2Faccount",
            response.Headers.Location?.OriginalString
        );
    }

    [Fact]
    public async Task GetAccount_WhenRequestedWithATrailingSlash_IsServedAsTheAccountPage()
    {
        using var factory = CreatePathFactory();
        await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
        using var client = CreateClient(factory);

        // The bundle links to the account page as its base, `/acme/account/`.
        using var response = await client.GetAsync("/acme/account/");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith(
            "/acme/account/login?ReturnUrl=",
            response.Headers.Location?.OriginalString,
            StringComparison.Ordinal
        );
    }

    #endregion

    #region Bundle Tests

    [Fact]
    public async Task GetLogin_WhenBundlePresent_SetsTheDocumentBaseToTheTenantsSurface()
    {
        var bundleRoot = CreateBundle();
        try
        {
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var response = await client.GetAsync("/acme/account/login");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.StartsWith(
                "<!doctype html><html><head><base href=\"/acme/account/\" /><script",
                html,
                StringComparison.Ordinal
            );
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetAsset_WhenTenantIsSelectedByPath_ServesTheBundleFileBeneathTheTenantRoute()
    {
        var bundleRoot = CreateBundle();
        try
        {
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var response = await client.GetAsync("/acme/account/assets/app.js");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
            var assetBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(BundleScript, assetBody);
            var entityTag = response.Headers.ETag;
            Assert.NotNull(entityTag);

            // The validator lets the browser revalidate the file without downloading it again.
            using var revalidation = new HttpRequestMessage(
                HttpMethod.Get,
                "/acme/account/assets/app.js"
            );
            revalidation.Headers.IfNoneMatch.Add(entityTag);
            using var revalidated = await client.SendAsync(revalidation);
            Assert.Equal(HttpStatusCode.NotModified, revalidated.StatusCode);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetAsset_WhenTheTenantIsUnknown_ServesTheFileWithoutResolvingTheTenant()
    {
        var bundleRoot = CreateBundle();
        try
        {
            using var factory = CreatePathFactory(bundleRoot.FullName);
            using var client = CreateClient(factory);

            using var response = await client.GetAsync("/nobody/account/assets/app.js");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var assetBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(BundleScript, assetBody);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetAsset_WhenTheFileIsServed_LetsTheBrowserKeepItForAYear()
    {
        var bundleRoot = CreateBundle();
        try
        {
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var response = await client.GetAsync("/acme/account/assets/app.js");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var cacheControl = response.Headers.CacheControl;
            Assert.NotNull(cacheControl);
            Assert.True(cacheControl.Public);
            Assert.Equal(TimeSpan.FromDays(365), cacheControl.MaxAge);
            Assert.Contains(cacheControl.Extensions, extension => extension.Name == "immutable");
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("favicon-abc123.ico", "image/x-icon")]
    [InlineData("favicon-abc123.svg", "image/svg+xml")]
    [InlineData("apple-touch-icon-abc123.png", "image/png")]
    public async Task GetAsset_WhenTheFileIsAnIcon_ServesItWithItsImageType(
        string fileName,
        string contentType
    )
    {
        var bundleRoot = CreateBundle();
        try
        {
            var iconPath = Path.Combine(bundleRoot.FullName, "assets", fileName);
            await File.WriteAllTextAsync(iconPath, "icon", SecureEncoding.UTF8);
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);
            var requestPath = $"/acme/account/assets/{fileName}";

            using var response = await client.GetAsync(requestPath);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("instrument-sans-latin-wdth-normal-abc123.woff2", "font/woff2")]
    [InlineData("OFL-Instrument-Sans-abc123.txt", "text/plain")]
    public async Task GetAsset_WhenTheFileIsATypefaceOrItsLicense_ServesItWithItsType(
        string fileName,
        string contentType
    )
    {
        var bundleRoot = CreateBundle();
        try
        {
            var assetPath = Path.Combine(bundleRoot.FullName, "assets", fileName);
            await File.WriteAllTextAsync(assetPath, "asset", SecureEncoding.UTF8);
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);
            var requestPath = $"/acme/account/assets/{fileName}";

            using var response = await client.GetAsync(requestPath);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("/account/assets/app.js")]
    [InlineData("/acme/account/assets/missing.js")]
    [InlineData("/acme/account/assets")]
    [InlineData("/acme/account/index.html")]
    public async Task GetAsset_WhenThePathNamesNoFileOfTheTenantsBundle_ReturnsNotFound(string path)
    {
        var bundleRoot = CreateBundle();
        try
        {
            using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Null(response.Headers.CacheControl);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    #endregion

    #region Session Cookie Tests

    [Fact]
    public async Task PostLogin_WhenTenantIsSelectedByPath_NamesTheSessionForThatTenant()
    {
        using var factory = CreatePathFactory();
        await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
        await SeedTenantAsync(factory, "beta", settings: NoSettings, CancellationToken.None);
        await SeedLocalAccountAsync(factory, "acme", CancellationToken.None);
        using var client = CreateClient(factory);

        using var login = await SignInAsync(client, "/acme", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Found, login.StatusCode);
        Assert.Equal("/acme/foo", login.Headers.Location?.OriginalString);
        var setCookie = ReadSetCookie(login, SessionCookieName);
        Assert.NotNull(setCookie);
        Assert.StartsWith($"{AcmeSessionCookieName}=", setCookie, StringComparison.Ordinal);
        Assert.Contains("path=/", ReadAttributes(setCookie));

        var sessionCookie = setCookie.Split(';')[0];
        using var acmeMe = await GetWithCookieAsync(
            client,
            "/acme/account/me",
            sessionCookie,
            CancellationToken.None
        );
        Assert.Equal(HttpStatusCode.OK, acmeMe.StatusCode);
        using var betaMe = await GetWithCookieAsync(
            client,
            "/beta/account/me",
            sessionCookie,
            CancellationToken.None
        );
        Assert.NotEqual(HttpStatusCode.OK, betaMe.StatusCode);
    }

    [Fact]
    public async Task PostLogout_WhenTenantIsSelectedByPath_ClearsTheTenantsCookieAndReturnsToItsLoginPage()
    {
        using var factory = CreatePathFactory();
        await SeedTenantAsync(factory, "acme", settings: NoSettings, CancellationToken.None);
        await SeedLocalAccountAsync(factory, "acme", CancellationToken.None);
        using var client = CreateClient(factory);
        using var login = await SignInAsync(client, "/acme", CancellationToken.None);
        var sessionCookie = ReadSetCookie(login, SessionCookieName)!.Split(';')[0];

        // Mint antiforgery tokens bound to the authenticated session.
        using var loginPage = await GetWithCookieAsync(
            client,
            "/acme/account/login",
            sessionCookie,
            CancellationToken.None
        );
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        var requestToken = ReadSetCookieValue(loginPage, AntiforgeryRequestCookieName);
        var cookieToken = ReadSetCookie(loginPage, AntiforgeryCookiePrefix)?.Split(';')[0];
        Assert.NotNull(requestToken);
        Assert.NotNull(cookieToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/acme/account/logout");
        request.Headers.Add("Cookie", $"{sessionCookie}; {cookieToken}");
        request.Content = new FormUrlEncodedContent(
            new Dictionary<string, string> { [AntiforgeryFieldName] = requestToken }
        );
        using var logout = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, logout.StatusCode);
        Assert.Equal("/acme/account/login", logout.Headers.Location?.OriginalString);
        var clearing = ReadSetCookie(logout, SessionCookieName);
        Assert.NotNull(clearing);
        Assert.StartsWith($"{AcmeSessionCookieName}=", clearing, StringComparison.Ordinal);
        Assert.Contains("path=/", ReadAttributes(clearing));
    }

    #endregion

    #region Branding Tests

    [Fact]
    public async Task GetLogin_WhenBundlePresent_EmbedsTheTenantsBranding()
    {
        var bundleRoot = CreateBundle();
        try
        {
            await using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(
                factory,
                "acme",
                new Dictionary<string, object>
                {
                    [InteractiveSettingNames.BrandingDisplayName] = "Acme",
                    [InteractiveSettingNames.BrandingPrimaryColor] = "#1565c0",
                    [InteractiveSettingNames.BrandingColorMode] = "dark",
                },
                CancellationToken.None
            );
            await SeedTenantAsync(factory, "beta", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var acmeResponse = await client.GetAsync("/acme/account/login");
            using var betaResponse = await client.GetAsync("/beta/account/login");

            Assert.Equal(HttpStatusCode.OK, acmeResponse.StatusCode);
            // The embedded branding is as fresh as the page: every page that issues antiforgery tokens is sent
            // no-cache, no-store (ADR-1253).
            Assert.True(acmeResponse.Headers.CacheControl?.NoStore);
            Assert.True(acmeResponse.Headers.CacheControl?.NoCache);
            var acmeHtml = await acmeResponse.Content.ReadAsStringAsync();
            Assert.Contains(
                "<script type=\"application/json\" id=\"branding\">"
                    + "{\"displayName\":\"Acme\",\"primaryColor\":\"#1565c0\",\"mode\":\"dark\","
                    + "\"environment\":{\"type\":\"development\"}}</script>",
                acmeHtml,
                StringComparison.Ordinal
            );
            Assert.Equal(HttpStatusCode.OK, betaResponse.StatusCode);
            var betaHtml = await betaResponse.Content.ReadAsStringAsync();
            Assert.Contains(
                "<script type=\"application/json\" id=\"branding\">"
                    + "{\"environment\":{\"type\":\"development\"}}</script>",
                betaHtml,
                StringComparison.Ordinal
            );
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetLogin_WhenTheTenantSetsAFavicon_LinksItAndAdmitsItsOrigin()
    {
        var bundleRoot = CreateBundle(BundleIndexHtmlWithIcons);
        try
        {
            await using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(
                factory,
                "acme",
                new Dictionary<string, object>
                {
                    [InteractiveSettingNames.BrandingFaviconUri] =
                        "https://cdn.acme.example/tab.ico",
                },
                CancellationToken.None
            );
            await SeedTenantAsync(factory, "beta", settings: NoSettings, CancellationToken.None);
            using var client = CreateClient(factory);

            using var acmeResponse = await client.GetAsync("/acme/account/login");
            using var betaResponse = await client.GetAsync("/beta/account/login");

            Assert.Equal(HttpStatusCode.OK, acmeResponse.StatusCode);
            var acmeHtml = await acmeResponse.Content.ReadAsStringAsync();
            Assert.Contains(
                "<link rel=\"icon\" href=\"https://cdn.acme.example/tab.ico\" />",
                acmeHtml,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("favicon-ab12", acmeHtml, StringComparison.Ordinal);
            var policy = Assert.Single(acmeResponse.Headers.GetValues("Content-Security-Policy"));
            var imgSrc = Assert.Single(
                policy.Split(';', StringSplitOptions.TrimEntries),
                directive => directive.StartsWith("img-src ", StringComparison.Ordinal)
            );
            Assert.Contains("https://cdn.acme.example", imgSrc, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, betaResponse.StatusCode);
            var betaHtml = await betaResponse.Content.ReadAsStringAsync();
            Assert.Contains("favicon-ab12", betaHtml, StringComparison.Ordinal);
            Assert.Contains("apple-touch-icon-ab12", betaHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("cdn.acme.example", betaHtml, StringComparison.Ordinal);
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetAuthorize_WhenTheErrorPageIsServedWithTheBundle_EmbedsTheTenantsBranding()
    {
        var bundleRoot = CreateBundle();
        try
        {
            await using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(
                factory,
                "acme",
                new Dictionary<string, object>
                {
                    [InteractiveSettingNames.BrandingDisplayName] = "Acme",
                },
                CancellationToken.None
            );
            using var client = CreateClient(factory);

            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"/acme/oauth2/authorize?{OpenIdProtocol.Parameters.ClientId}=unknown-client"
            );
            request.Headers.Accept.ParseAdd("text/html");
            using var response = await client.SendAsync(request);

            var html = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(
                "<base href=\"/acme/account/\" /><script type=\"application/json\" id=\"branding\">"
                    + "{\"displayName\":\"Acme\",\"environment\":{\"type\":\"development\"}}</script>",
                html,
                StringComparison.Ordinal
            );
            Assert.Contains(
                $"data-error-code=\"{OpenIdProtocol.ErrorCodes.InvalidClient}\"",
                html,
                StringComparison.Ordinal
            );
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task GetLogin_WhenTheTenantDeclaresItsEnvironment_EmbedsTheEnvironmentOnlyWhenNotProduction()
    {
        var bundleRoot = CreateBundle();
        try
        {
            await using var factory = CreatePathFactory(bundleRoot.FullName);
            await SeedTenantAsync(
                factory,
                "acme",
                new Dictionary<string, object>
                {
                    [OpenIdSettingNames.EnvironmentType] = OpenIdConstants
                        .TenantEnvironmentTypes
                        .Staging,
                    [OpenIdSettingNames.EnvironmentName] = "sandbox",
                },
                CancellationToken.None
            );
            await SeedTenantAsync(
                factory,
                "beta",
                new Dictionary<string, object>
                {
                    [OpenIdSettingNames.EnvironmentType] = OpenIdConstants
                        .TenantEnvironmentTypes
                        .Production,
                },
                CancellationToken.None
            );
            using var client = CreateClient(factory);

            using var acmeResponse = await client.GetAsync("/acme/account/login");
            using var betaResponse = await client.GetAsync("/beta/account/login");

            Assert.Equal(HttpStatusCode.OK, acmeResponse.StatusCode);
            var acmeHtml = await acmeResponse.Content.ReadAsStringAsync();
            Assert.Contains(
                "<script type=\"application/json\" id=\"branding\">"
                    + "{\"environment\":{\"type\":\"staging\",\"name\":\"sandbox\"}}</script>",
                acmeHtml,
                StringComparison.Ordinal
            );
            Assert.Equal(HttpStatusCode.OK, betaResponse.StatusCode);
            var betaHtml = await betaResponse.Content.ReadAsStringAsync();
            Assert.Contains(
                "<script type=\"application/json\" id=\"branding\">{}</script>",
                betaHtml,
                StringComparison.Ordinal
            );
        }
        finally
        {
            bundleRoot.Delete(recursive: true);
        }
    }

    #endregion

    private static async ValueTask<HttpResponseMessage> SignInAsync(
        HttpClient client,
        string tenantPath,
        CancellationToken cancellationToken
    )
    {
        var loginPath = $"{tenantPath}/account/login";
        var returnUrl = $"{tenantPath}/foo";

        using var loginPage = await client.GetAsync(
            $"{loginPath}?ReturnUrl={Uri.EscapeDataString(returnUrl)}",
            cancellationToken
        );
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        var requestToken = ReadSetCookieValue(loginPage, AntiforgeryRequestCookieName);
        var cookieToken = ReadSetCookie(loginPage, AntiforgeryCookiePrefix)?.Split(';')[0];
        Assert.NotNull(requestToken);
        Assert.NotNull(cookieToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, loginPath);
        request.Headers.Add("Cookie", cookieToken);
        request.Content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["username"] = UserName,
                ["password"] = Password,
                ["ReturnUrl"] = returnUrl,
                [AntiforgeryFieldName] = requestToken,
            }
        );
        return await client.SendAsync(request, cancellationToken);
    }

    private static async ValueTask<HttpResponseMessage> GetWithCookieAsync(
        HttpClient client,
        string path,
        string cookie,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request, cancellationToken);
    }

    private static string? ReadSetCookie(HttpResponseMessage response, string namePrefix) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(cookie =>
                cookie.StartsWith(namePrefix, StringComparison.Ordinal)
            )
            : null;

    private static string[] ReadAttributes(string setCookie) =>
        [.. setCookie.Split(';').Skip(1).Select(x => x.Trim().ToLowerInvariant())];

    private static string? ReadSetCookieValue(HttpResponseMessage response, string name)
    {
        var firstPart = ReadSetCookie(response, $"{name}=")?.Split(';')[0];
        return firstPart is null ? null : Uri.UnescapeDataString(firstPart[(name.Length + 1)..]);
    }

    private static async ValueTask SeedTenantAsync(
        HostApplicationFactory factory,
        string tenantId,
        IReadOnlyDictionary<string, object> settings,
        CancellationToken cancellationToken
    )
    {
        await factory.EnsureTeamAsync(cancellationToken);
        using var scope = factory.Services.CreateScope();
        var storeManagerFactory = scope.ServiceProvider.GetRequiredService<IStoreManagerFactory>();
        await using var storeManager = await storeManagerFactory.CreateAsync(cancellationToken);

        var tenant = new PersistedTenantBuilder
        {
            TenantId = tenantId,
            Issuer = $"http://localhost/{tenantId}",
            Settings = JsonSerializer.SerializeToElement(settings),
        }.Build();
        await storeManager.GetStore<ITenantStore>().AddAsync(tenant, cancellationToken);
        await storeManager.SaveChangesAsync(cancellationToken);

        await storeManager
            .GetStore<IConnectionStore>()
            .AddAsync(CreateLocalConnection(tenantId), cancellationToken);
        await storeManager.SaveChangesAsync(cancellationToken);
    }

    private static PersistedConnection CreateLocalConnection(string tenantId) =>
        new()
        {
            TenantId = tenantId,
            ConnectionId = LocalConnectionId,
            Name = ConnectionDefaults.Name,
            Strategy = ConnectionStrategyNames.Local,
            DisplayName = "Username and password",
            IsSystem = false,
            IsEnabled = true,
            Options = JsonSerializer.SerializeToElement(
                new LocalConnectionOptions { Store = LocalAccountStoreNames.Default }
            ),
            Settings = new PersistedConnectionSettings
            {
                TenantId = tenantId,
                ConnectionId = LocalConnectionId,
                Value = JsonElements.EmptyObject,
            },
        };

    private static async ValueTask SeedLocalAccountAsync(
        HostApplicationFactory factory,
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        using var scope = factory.Services.CreateScope();
        var storeManagerFactory = scope.ServiceProvider.GetRequiredService<IStoreManagerFactory>();
        await using var storeManager = await storeManagerFactory.CreateAsync(cancellationToken);

        // The store hashes the credential and generates the security stamp internally.
        await HostApplicationFactory
            .GetLocalAccountStore(
                scope.ServiceProvider,
                storeManager,
                CreateLocalConnection(tenantId)
            )
            .AddAsync(
                new PersistedLocalAccount
                {
                    TenantId = tenantId,
                    ConnectionId = LocalConnectionId,
                    LocalAccountId = Guid.NewGuid().ToString("N"),
                    UserName = UserName,
                    DisplayName = UserName,
                    Email = null,
                    EmailVerified = false,
                    IsEnabled = true,
                    Claims = [],
                    ConcurrencyToken = string.Empty,
                },
                SecureEncoding.UTF8.GetBytes(Password),
                cancellationToken
            );
        await storeManager.SaveChangesAsync(cancellationToken);
    }
}
