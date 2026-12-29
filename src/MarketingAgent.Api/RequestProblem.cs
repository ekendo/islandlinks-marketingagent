namespace MarketingAgent.Api;

internal sealed class RequestProblem(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}
