using System.Net;
using System.Security.Authentication;
using EnteAdmin.Core.Health;

namespace EnteAdmin.Core.Tests;

public class HealthCheckerTests
{
    private static Task<HealthResult> CheckAsync(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new HealthChecker(new StubHandler(respond)).CheckAsync(new Uri("https://server.example/ping"));

    [Fact]
    public async Task Only_sends_get_requests_without_credentials()
    {
        HttpRequestMessage? sent = null;
        var result = await CheckAsync(request =>
        {
            sent = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        Assert.Equal(HealthState.Healthy, result.State);
        Assert.Equal(HttpMethod.Get, sent!.Method);
        Assert.Empty(sent.Headers);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task Other_status_codes_are_not_healthy(HttpStatusCode code) =>
        Assert.Equal(HealthState.UnexpectedStatus, (await CheckAsync(_ => new HttpResponseMessage(code))).State);

    [Fact]
    public async Task An_invalid_certificate_is_its_own_problem() => Assert.Equal(
        HealthState.InvalidCertificate,
        (await CheckAsync(_ => throw new HttpRequestException("ssl", new AuthenticationException()))).State);

    [Fact]
    public async Task A_refused_connection_is_unreachable() => Assert.Equal(
        HealthState.Unreachable,
        (await CheckAsync(_ => throw new HttpRequestException(HttpRequestError.ConnectionError))).State);

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
