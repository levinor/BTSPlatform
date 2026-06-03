using Microsoft.Extensions.DependencyInjection;

namespace BTSPlatform.Application.Common.CQRS;

public sealed class QueryDispatcher : IQueryDispatcher
{
    private readonly IServiceProvider _serviceProvider;

    public QueryDispatcher(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<TResult> DispatchAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken)
        where TQuery : IQuery<TResult>
    {
        var handlerType = typeof(IQueryHandler<,>).MakeGenericType(typeof(TQuery), typeof(TResult));
        var handler = _serviceProvider.GetService(handlerType);

        if (handler is null)
        {
            throw new InvalidOperationException($"No handler registered for query {typeof(TQuery).Name}");
        }

        var method = handlerType.GetMethod("HandleAsync");
        if (method is null)
        {
            throw new InvalidOperationException($"Query handler {handlerType.Name} has no HandleAsync method");
        }

        var result = method.Invoke(handler, [query, cancellationToken]);
        if (result is Task resultTask)
        {
            await resultTask.ConfigureAwait(false);
            var resultProperty = resultTask.GetType().GetProperty("Result");
            return (TResult)resultProperty!.GetValue(resultTask)!;
        }

        throw new InvalidOperationException("Query handler did not return a Task");
    }
}