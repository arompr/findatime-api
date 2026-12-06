public sealed class TransactionEndpointFilter : IEndpointFilter
{
    private readonly IReadOnlyCollection<Type> _commitOn;

    public TransactionEndpointFilter(IReadOnlyCollection<Type> commitOn)
    {
        this._commitOn = commitOn;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var runner = context.HttpContext.RequestServices.GetRequiredService<TransactionRunner>();
        return await runner.Run(() => next(context).AsTask(), this._commitOn);
    }
}

public static class TransactionEndpointExtensions
{
    public static RouteHandlerBuilder WithTransaction(this RouteHandlerBuilder builder, params Type[] commitOn) =>
        builder.AddEndpointFilter(new TransactionEndpointFilter(commitOn));
}
