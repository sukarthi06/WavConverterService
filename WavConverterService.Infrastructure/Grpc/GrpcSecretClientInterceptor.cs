using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Options;

namespace WavConverterService.Infrastructure.Grpc;

/// <summary>Adds the shared secret to every call to the Recording gRPC service.</summary>
public sealed class GrpcSecretClientInterceptor(IOptionsMonitor<GrpcAuthOptions> options) : Interceptor
{
    private const string HeaderName = "x-grpc-secret";

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var headers = new Metadata();
        foreach (var entry in context.Options.Headers ?? new Metadata())
            headers.Add(entry);
        headers.Add(HeaderName, options.CurrentValue.Secret);

        var withSecret = new ClientInterceptorContext<TRequest, TResponse>(
            context.Method, context.Host, context.Options.WithHeaders(headers));

        return continuation(request, withSecret);
    }
}