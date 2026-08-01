using Polly;
using System.Net.Http;

namespace AutoTranslator.Services.Http;

public static class HttpClientPolicies
{
    public static IAsyncPolicy<HttpResponseMessage> GetTimeoutPolicy()
    {
        return Policy.TimeoutAsync<HttpResponseMessage>(120);
    }
}
