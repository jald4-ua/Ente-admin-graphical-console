using System.Security.Authentication;

namespace EnteAdmin.Core.Health;

public enum HealthState
{
    Healthy,
    UnexpectedStatus,
    InvalidCertificate,
    Unreachable,
    TimedOut,
}

public sealed record HealthResult(HealthState State, string Message);

public interface IHealthChecker
{
    Task<HealthResult> CheckAsync(Uri url, CancellationToken cancellationToken = default);
}

/// <summary>
/// Lecturas GET sin credenciales. SEGURIDAD: se usa la validación TLS normal de Windows; no hay forma de desactivarla.
/// </summary>
public sealed class HealthChecker : IHealthChecker, IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly HttpClient _client;

    public HealthChecker()
        : this(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
    }

    public HealthChecker(HttpMessageHandler handler) => _client = new HttpClient(handler) { Timeout = Timeout };

    public async Task<HealthResult> CheckAsync(Uri url, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var code = (int)response.StatusCode;
            return response.IsSuccessStatusCode
                ? new HealthResult(HealthState.Healthy, "Responde correctamente y su certificado es válido.")
                : new HealthResult(HealthState.UnexpectedStatus, $"Responde, pero con el código HTTP {code}.");
        }
        catch (HttpRequestException exception) when (IsCertificateProblem(exception))
        {
            return new HealthResult(HealthState.InvalidCertificate, "No hay conexión segura: el certificado no es válido, ha caducado o no corresponde a esta dirección.");
        }
        catch (HttpRequestException exception)
        {
            return new HealthResult(HealthState.Unreachable, $"No se pudo conectar ({exception.HttpRequestError}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new HealthResult(HealthState.TimedOut, $"No respondió en {Timeout.TotalSeconds:0} segundos.");
        }
    }

    public void Dispose() => _client.Dispose();

    private static bool IsCertificateProblem(HttpRequestException exception) =>
        exception.HttpRequestError == HttpRequestError.SecureConnectionError
        || exception.InnerException is AuthenticationException;
}
