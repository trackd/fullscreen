using System.Security;
using System.Management.Automation;
using fullscreen.Commands;
using fullscreen.Monitoring;

namespace fullscreen.Tests;

[TestClass]
public sealed class MonitorSudoTests {
    [TestMethod]
    public void CredentialReuseRequiresSudoOptInAndExplicitPasswordsTakePrecedence() {
        using var shared = Password();
        using var different = Password();
        using var empty = new SecureString();
        var credential = new PSCredential("remote-user", shared);
        Assert.IsNull(MonitorSudo.ResolvePassword(false, null, credential));
        Assert.IsNull(MonitorSudo.ResolvePassword(false, different, credential));
        Assert.AreSame(shared, MonitorSudo.ResolvePassword(true, null, credential));
        Assert.AreSame(shared, MonitorSudo.ResolvePassword(true, empty, credential));
        Assert.AreSame(different, MonitorSudo.ResolvePassword(true, different, credential));
        Assert.IsNull(MonitorSudo.ResolvePassword(true, null, null));
        Assert.IsNull(MonitorSudo.ResolvePassword(true, empty, null));
        Assert.IsNull(MonitorSudo.ResolvePassword(true, null, PSCredential.Empty));
        Assert.AreEqual(1, shared.Length);
        Assert.AreEqual(1, different.Length);
    }

    [TestMethod]
    public void SudoTransformationExtractsCredentialPasswordsWithoutCopyingOrDecrypting() {
        using var password = Password();
        var credential = new PSCredential("ignored-for-sudo", password);
        var transform = new SudoPasswordTransformationAttribute();
        Assert.AreSame(password, transform.Transform(null!, credential));
        Assert.AreSame(password, transform.Transform(null!, PSObject.AsPSObject(credential)));
        Assert.AreSame(password, transform.Transform(null!, password));
        Assert.IsNull(transform.Transform(null!, null!));
        Assert.IsNull(transform.Transform(null!, PSCredential.Empty));
        Assert.AreEqual(1, password.Length);
    }

    [TestMethod]
    public void NoChallengeSkipsAuthentication() {
        using var source = new Source { Required = false };
        using var password = Password();
        Assert.AreEqual(SudoPreparation.NotNeeded, MonitorSudo.Prepare(source, password, CancellationToken.None));
        Assert.AreEqual(1, source.Samples);
        Assert.AreEqual(0, source.Authentications);
        Assert.IsNull(new ShowSystemMonitorCommand().Sudo);
    }

    [TestMethod]
    public void AuthenticationUsesADisposedSecretCopyAndPreservesCallerOwnership() {
        using var source = new Source { Required = true, Accept = true };
        using var original = Password();
        var result = MonitorSudo.Prepare(source, original, CancellationToken.None);
        Assert.AreEqual(SudoPreparation.Authenticated, result);
        Assert.AreEqual(1, source.Authentications);
        Assert.AreEqual(CollectorMetrics.Gpu, source.Requested);
        Assert.IsNotNull(source.Received);
        Assert.AreNotSame(original, source.Received);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = source.Received.Length);
        Assert.AreEqual(1, original.Length);
    }

    [TestMethod]
    public void NullAndEmptyPasswordsNeverAttemptAuthentication() {
        using var source = new Source { Required = true };
        using var empty = new SecureString();
        Assert.AreEqual(SudoPreparation.NotNeeded, MonitorSudo.Prepare(source, null, CancellationToken.None));
        Assert.AreEqual(SudoPreparation.NotNeeded, MonitorSudo.Prepare(source, empty, CancellationToken.None));
        Assert.AreEqual(0, source.Authentications);
        Assert.AreEqual(0, source.Samples, "Passwordless mode leaves ordinary collection to the sampling loop.");
    }

    [TestMethod]
    public void RejectedAuthenticationIsOneAttemptAndReportsFailure() {
        using var source = new Source { Required = true, Accept = false };
        using var password = Password();
        Assert.AreEqual(SudoPreparation.Failed, MonitorSudo.Prepare(source, password, CancellationToken.None));
        Assert.AreEqual(1, source.Authentications);
        Assert.AreEqual(1, source.Samples);
    }

    [TestMethod]
    public void CancellationPreventsSamplingAndAuthentication() {
        using var source = new Source { Required = true };
        using var password = Password();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => MonitorSudo.Prepare(source, password, cancellation.Token));
        Assert.AreEqual(0, source.Samples);
        Assert.AreEqual(0, source.Authentications);
    }

    [TestMethod]
    public void AuthenticationFailureDisposesOnlyTheTemporarySecret() {
        using var source = new Source { Required = true, ThrowOnAuthentication = true };
        using var password = Password();
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSudo.Prepare(source, password, CancellationToken.None));
        Assert.IsNotNull(source.Received);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = source.Received.Length);
        Assert.AreEqual(1, password.Length);
    }

    private static SecureString Password() {
        var result = new SecureString();
        result.AppendChar('x');
        result.MakeReadOnly();
        return result;
    }

    private sealed class Source : IMonitorSource, IMonitorSudoSource {
        internal bool Required, Accept, ThrowOnAuthentication;
        internal int Samples, Authentications;
        internal CollectorMetrics Requested;
        internal SecureString? Received;
        public string Label => "debian-fixture";
        public bool IsRemote => true;
        public string SudoReason => "Read GPU counters for this fixture";
        public void Sample(CollectorFrame destination, CancellationToken cancellationToken) => Sample(destination, CollectorMetrics.All, cancellationToken);
        public void Sample(CollectorFrame destination, CollectorMetrics metrics, CancellationToken cancellationToken) {
            Samples++;
            Requested = metrics;
        }
        public bool NeedsSudoAuthentication(CancellationToken token) => Required;
        public bool AuthenticateSudo(SecureString password, CancellationToken token) {
            Authentications++;
            Received = password;
            _ = password.Length;
            if (ThrowOnAuthentication) {
                throw new InvalidOperationException("fixture failure");
            }
            return Accept;
        }
        public void Dispose() { }
    }
}
