using OtpNet;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>An authenticator app. Each accepted code is used up, so tests take the codes of different steps.</summary>
public static class AuthenticatorApp
{
    private const int StepSeconds = 30;

    public static string ReadCode(string key, int stepOffset = 0) =>
        new Totp(Base32Encoding.ToBytes(key)).ComputeTotp(DateTime.UtcNow.AddSeconds(stepOffset * StepSeconds));
}
