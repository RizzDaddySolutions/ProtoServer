using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Configuration;
using Opc.Ua.Server;
using ProtoServer.Core;

namespace ProtoServer.Server;

/// <summary>Starts/stops the OPC UA endpoint that exposes the gateway's tags.</summary>
public sealed class OpcUaHost : IAsyncDisposable
{
    private readonly GatewayEngine _engine;
    private readonly ILogger _log;
    private ApplicationInstance? _app;
    private ProtoStandardServer? _server;

    public OpcUaHost(GatewayEngine engine, ILogger log)
    {
        _engine = engine;
        _log = log;
    }

    public bool IsRunning => _server is not null;

    /// <summary>The OPC UA ServiceLevel (0..255) that redundancy-aware clients use to pick a server. 200+ is healthy.</summary>
    public byte ServiceLevel
    {
        get => _serviceLevel;
        set { _serviceLevel = value; _server?.SetServiceLevel(value); }
    }
    private byte _serviceLevel = 255;
    public string EndpointUrl { get; private set; } = "";

    public async Task StartAsync()
    {
        if (_server is not null) return;
        var s = _engine.Config.Server;

        var host = Utils.GetHostName();
        var pki = Path.Combine(ConfigStore.DataDirectory, "pki");
        EndpointUrl = $"opc.tcp://{host}:{s.Port}/ProtoServer";

        // Keep the certificate the server already has (clients trust it). One made before the rename to ProtoServer
        // has O=RizzServer and a RizzServer application URI: asking for O=ProtoServer would find it by name but not
        // load its private key ("Cannot access private key"), and the server would not start.
        var subjectName = $"CN={s.ApplicationName}, O=ProtoServer, DC={host}";
        var applicationUri = $"urn:{host}:ProtoServer";
        if (FindExistingCertificate(Path.Combine(pki, "own"), s.ApplicationName) is { } existing)
        {
            subjectName = existing.Subject;
            applicationUri = existing.ApplicationUri ?? applicationUri;
        }

        var userPolicies = new UserTokenPolicyCollection();
        if (s.AllowAnonymous) userPolicies.Add(new UserTokenPolicy(UserTokenType.Anonymous));
        if (s.Users.Count > 0) userPolicies.Add(new UserTokenPolicy(UserTokenType.UserName));
        if (userPolicies.Count == 0)
            throw new InvalidOperationException("Anonymous access is disabled and no users are defined. Add a user or allow anonymous access.");

        var config = new ApplicationConfiguration
        {
            ApplicationName = s.ApplicationName,
            ApplicationType = ApplicationType.Server,
            ApplicationUri = applicationUri,
            ProductUri = "urn:protoserver",
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = "Directory",
                    StorePath = Path.Combine(pki, "own"),
                    SubjectName = subjectName,
                },
                TrustedIssuerCertificates = new CertificateTrustList { StoreType = "Directory", StorePath = Path.Combine(pki, "issuer") },
                TrustedPeerCertificates = new CertificateTrustList { StoreType = "Directory", StorePath = Path.Combine(pki, "trusted") },
                RejectedCertificateStore = new CertificateStoreIdentifier { StoreType = "Directory", StorePath = Path.Combine(pki, "rejected") },
                AutoAcceptUntrustedCertificates = s.AutoAcceptCertificates,
                AddAppCertToTrustedStore = true,
            },
            TransportConfigurations = new TransportConfigurationCollection(),
            TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },
            ServerConfiguration = new ServerConfiguration
            {
                BaseAddresses = { $"opc.tcp://0.0.0.0:{s.Port}/ProtoServer" },
                SecurityPolicies =
                {
                    new ServerSecurityPolicy { SecurityMode = MessageSecurityMode.SignAndEncrypt, SecurityPolicyUri = SecurityPolicies.Basic256Sha256 },
                },
                UserTokenPolicies = userPolicies,
                MinRequestThreadCount = 5,
                MaxRequestThreadCount = 100,
                MaxQueuedRequestCount = MaxQueuedRequests(_engine.Tags.Count),
            },
            TraceConfiguration = new TraceConfiguration(),
        };

        if (s.AllowNoSecurity)
            config.ServerConfiguration.SecurityPolicies.Add(
                new ServerSecurityPolicy { SecurityMode = MessageSecurityMode.None, SecurityPolicyUri = SecurityPolicies.None });

        await config.Validate(ApplicationType.Server);
        if (s.AutoAcceptCertificates)
            config.CertificateValidator.CertificateValidation += (_, e) => e.Accept = true;

        _app = new ApplicationInstance(config) { ApplicationName = s.ApplicationName, ApplicationType = ApplicationType.Server };
        if (!await _app.CheckApplicationInstanceCertificates(true, 2048))
            throw new InvalidOperationException("Application certificate could not be created.");

        _server = new ProtoStandardServer(_engine, s) { InitialServiceLevel = _serviceLevel };
        await _app.Start(_server);
        _log.LogInformation("OPC UA server listening on {Url}", EndpointUrl);
    }

    /// <summary>
    /// How many requests may wait before the server answers BadServerTooBusy. Some clients (node-opcua, so RizzScada) send
    /// one CreateMonitoredItems request per tag, all at once, and do not retry a refused one: that tag stays bad. Leave room
    /// for several such clients (re)connecting together.
    /// </summary>
    internal static int MaxQueuedRequests(int tagCount) => (int)Math.Clamp(tagCount * 4L, 10_000, 1_000_000);

    /// <summary>
    /// The subject and application URI of a certificate in <paramref name="store"/> whose common name is
    /// <paramref name="commonName"/> and that has its private key next to it; null when there is none.
    /// </summary>
    internal static (string Subject, string? ApplicationUri)? FindExistingCertificate(string store, string commonName)
    {
        var certs = Path.Combine(store, "certs");
        if (!Directory.Exists(certs)) return null;
        foreach (var file in Directory.EnumerateFiles(certs, "*.der").Order(StringComparer.Ordinal))
        {
            try
            {
                if (!File.Exists(Path.Combine(store, "private", Path.GetFileNameWithoutExtension(file) + ".pfx"))) continue;
                using var cert = X509CertificateLoader.LoadCertificateFromFile(file);
                if (cert.GetNameInfo(X509NameType.SimpleName, false) != commonName) continue;
                return (cert.Subject, X509Utils.GetApplicationUrisFromCertificate(cert).FirstOrDefault());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
            {
                // unreadable or not a certificate: let the SDK deal with the store as before
            }
        }
        return null;
    }

    public async Task StopAsync()
    {
        if (_server is null) return;
        try { await _app!.StopAsync(); }
        finally
        {
            _server.Dispose();
            _server = null;
            _app = null;
        }
        _log.LogInformation("OPC UA server stopped");
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private sealed class ProtoStandardServer : StandardServer
    {
        private readonly GatewayEngine _engine;
        private readonly ServerSettings _settings;

        public ProtoStandardServer(GatewayEngine engine, ServerSettings settings)
        {
            _engine = engine;
            _settings = settings;
        }

        public byte InitialServiceLevel { get; init; } = 255;
        private IServerInternal? _internal;

        public void SetServiceLevel(byte level)
        {
            if (_internal?.ServerObject?.ServiceLevel is { } node)
            {
                node.Value = level;
                node.ClearChangeMasks(_internal.DefaultSystemContext, false);
            }
        }

        protected override void OnServerStarted(IServerInternal server)
        {
            base.OnServerStarted(server);
            _internal = server;
            SetServiceLevel(InitialServiceLevel);
            server.SessionManager.ImpersonateUser += OnImpersonateUser;
        }

        private void OnImpersonateUser(ISession session, ImpersonateEventArgs args)
        {
            switch (args.NewIdentity)
            {
                case AnonymousIdentityToken:
                    if (!_settings.AllowAnonymous)
                        throw ServiceResultException.Create(StatusCodes.BadIdentityTokenRejected, "Anonymous access is disabled.");
                    break;

                case UserNameIdentityToken token:
                    var lockKey = "opc:" + token.UserName;
                    if (_engine.LoginFailures.IsLocked(lockKey))
                    {
                        _engine.Audit?.Invoke("login-blocked", token.UserName, "opc-ua", "account temporarily locked after repeated failures");
                        throw ServiceResultException.Create(StatusCodes.BadUserAccessDenied, "Too many failed attempts; try again later.");
                    }
                    var user = _settings.Users.FirstOrDefault(u =>
                        string.Equals(u.Username, token.UserName, StringComparison.Ordinal));
                    var password = token.DecryptedPassword is { } raw ? System.Text.Encoding.UTF8.GetString(raw) : "";
                    // Verify against a dummy hash when the user is unknown so timing doesn't reveal valid names.
                    var ok = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash);
                    if (user is null || !ok)
                    {
                        var locked = _engine.LoginFailures.Fail(lockKey);
                        _engine.Audit?.Invoke("login-failed", token.UserName, "opc-ua", locked ? "locked for 5 minutes" : "wrong user name or password");
                        throw ServiceResultException.Create(StatusCodes.BadUserAccessDenied, "Invalid user name or password.");
                    }
                    _engine.LoginFailures.Succeed(lockKey);
                    _engine.Audit?.Invoke("login", token.UserName, "opc-ua", user.Role.ToString());
                    args.Identity = new UserIdentity(token);
                    break;

                default:
                    throw ServiceResultException.Create(StatusCodes.BadIdentityTokenRejected, "Unsupported identity token.");
            }
        }

        private static readonly string DummyHash = PasswordHasher.Hash("dummy");

        protected override MasterNodeManager CreateMasterNodeManager(IServerInternal server, ApplicationConfiguration configuration)
        {
            var nm = new ProtoNodeManager(server, configuration, _engine, _settings.NamespaceUri);
            return new MasterNodeManager(server, configuration, null, nm);
        }
    }
}
