using Microsoft.AspNetCore.Http.HttpResults;
using Order = eShop.Ordering.API.Application.Queries.Order;

public static class OrdersApi
{
    public static RouteGroupBuilder MapOrdersApiV1(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("api/orders").HasApiVersion(1.0);

        api.MapPut("/cancel", CancelOrderAsync);
        api.MapPut("/ship", ShipOrderAsync).RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
        api.MapGet("{orderId:int}", GetOrderAsync);
        api.MapGet("/", GetOrdersByUserAsync);
        api.MapPost("/draft", CreateOrderDraftAsync);
        api.MapPost("/", CreateOrderAsync);

        return api;
    }

    public static async Task<Results<Ok, NotFound, BadRequest<string>, ProblemHttpResult>> CancelOrderAsync(
        [FromHeader(Name = "x-requestid")] Guid requestId,
        CancelOrderCommand command,
        [AsParameters] OrderServices services)
    {
        if (requestId == Guid.Empty)
        {
            return TypedResults.BadRequest("Empty GUID is not valid for request ID");
        }

        if (!await CanAccessOrderAsync(command.OrderNumber, services))
        {
            return TypedResults.NotFound();
        }

        var requestCancelOrder = new IdentifiedCommand<CancelOrderCommand, bool>(command, requestId);

        services.Logger.LogInformation(
            "Sending command: {CommandName} - {IdProperty}: {CommandId} ({@Command})",
            requestCancelOrder.GetGenericTypeName(),
            nameof(requestCancelOrder.Command.OrderNumber),
            requestCancelOrder.Command.OrderNumber,
            requestCancelOrder);

        bool commandResult;
        try
        {
            commandResult = await services.Mediator.Send(requestCancelOrder);
        }
        catch (OrderingDomainException ex)
        {
            return TypedResults.BadRequest(ex.Message);
        }

        if (!commandResult)
        {
            return TypedResults.Problem(detail: "Cancel order failed to process.", statusCode: 500);
        }

        return TypedResults.Ok();
    }

    public static async Task<Results<Ok, BadRequest<string>, ProblemHttpResult>> ShipOrderAsync(
        [FromHeader(Name = "x-requestid")] Guid requestId,
        ShipOrderCommand command,
        [AsParameters] OrderServices services)
    {
        if (requestId == Guid.Empty)
        {
            return TypedResults.BadRequest("Empty GUID is not valid for request ID");
        }

        var requestShipOrder = new IdentifiedCommand<ShipOrderCommand, bool>(command, requestId);

        services.Logger.LogInformation(
            "Sending command: {CommandName} - {IdProperty}: {CommandId} ({@Command})",
            requestShipOrder.GetGenericTypeName(),
            nameof(requestShipOrder.Command.OrderNumber),
            requestShipOrder.Command.OrderNumber,
            requestShipOrder);

        bool commandResult;
        try
        {
            commandResult = await services.Mediator.Send(requestShipOrder);
        }
        catch (OrderingDomainException ex)
        {
            return TypedResults.BadRequest(ex.Message);
        }

        if (!commandResult)
        {
            return TypedResults.Problem(detail: "Ship order failed to process.", statusCode: 500);
        }

        return TypedResults.Ok();
    }

    public static async Task<Results<Ok<Order>, NotFound>> GetOrderAsync(int orderId, [AsParameters] OrderServices services)
    {
        if (!await CanAccessOrderAsync(orderId, services))
        {
            return TypedResults.NotFound();
        }

        try
        {
            var order = await services.Queries.GetOrderAsync(orderId);
            return TypedResults.Ok(order);
        }
        catch
        {
            return TypedResults.NotFound();
        }
    }

    public static async Task<Ok<IEnumerable<OrderSummary>>> GetOrdersByUserAsync([AsParameters] OrderServices services)
    {
        var userId = services.IdentityService.GetUserIdentity();
        var orders = await services.Queries.GetOrdersFromUserAsync(userId);
        return TypedResults.Ok(orders);
    }

    public static async Task<OrderDraftDTO> CreateOrderDraftAsync(CreateOrderDraftCommand command, [AsParameters] OrderServices services)
    {
        services.Logger.LogInformation(
            "Sending command: {CommandName} - {IdProperty}: {CommandId} ({@Command})",
            command.GetGenericTypeName(),
            nameof(command.BuyerId),
            command.BuyerId,
            command);

        return await services.Mediator.Send(command);
    }

    public static async Task<Results<Ok, BadRequest<string>>> CreateOrderAsync(
        [FromHeader(Name = "x-requestid")] Guid requestId,
        CreateOrderRequest request,
        [AsParameters] OrderServices services,
        ICatalogService catalog)
    {
        // Who is buying comes from the sign-in, never from the request.
        var userId = services.IdentityService.GetUserIdentity();

        services.Logger.LogInformation(
            "Sending command: {CommandName} - {IdProperty}: {CommandId}",
            request.GetGenericTypeName(),
            nameof(request.UserId),
            userId);

        if (requestId == Guid.Empty)
        {
            services.Logger.LogWarning(
                "Invalid IntegrationEvent - RequestId is missing - UserId: {UserId}",
                userId);
            return TypedResults.BadRequest("RequestId is missing.");
        }

        using (services.Logger.BeginScope(new List<KeyValuePair<string, object>> { new("IdentifiedCommandId", requestId) }))
        {
            if (request.Items is not { Count: > 0 })
            {
                return TypedResults.BadRequest("No order items found.");
            }

            // Likewise, names and prices come from the catalog.
            var products = (await catalog.GetProductsAsync(request.Items.Select(item => item.ProductId).Distinct()))
                .ToDictionary(product => product.Id);
            if (request.Items.Any(item => !products.ContainsKey(item.ProductId)))
            {
                return TypedResults.BadRequest("The order contains a product that isn't in the catalog.");
            }

            var items = request.Items.Select(item => new BasketItem
            {
                Id = item.Id,
                ProductId = item.ProductId,
                ProductName = products[item.ProductId].Name,
                UnitPrice = products[item.ProductId].Price,
                Quantity = item.Quantity,
                PictureUrl = item.PictureUrl
            }).ToList();

            var createOrderCommand = new CreateOrderCommand(items, userId, services.IdentityService.GetUserName(), request.City, request.Street,
                request.State, request.Country, request.ZipCode,
                request.PaymentToken);

            var requestCreateOrder = new IdentifiedCommand<CreateOrderCommand, bool>(createOrderCommand, requestId);

            services.Logger.LogInformation(
                "Sending command: {CommandName} - {IdProperty}: {CommandId} - RequestId: {RequestId}",
                requestCreateOrder.GetGenericTypeName(),
                nameof(requestCreateOrder.Command.UserId),
                requestCreateOrder.Command.UserId,
                requestCreateOrder.Id);

            bool result;
            try
            {
                result = await services.Mediator.Send(requestCreateOrder);
            }
            catch (OrderingDomainException ex)
            {
                // The order itself is invalid, so trying again can't help. Other failures surface as a 500, which clients retry.
                services.Logger.LogWarning(ex, "CreateOrderCommand rejected - RequestId: {RequestId}", requestId);
                return TypedResults.BadRequest(ex.Message);
            }

            if (result)
            {
                services.Logger.LogInformation("CreateOrderCommand succeeded - RequestId: {RequestId}", requestId);
            }
            else
            {
                services.Logger.LogWarning("CreateOrderCommand failed - RequestId: {RequestId}", requestId);
                return TypedResults.BadRequest("The order could not be created.");
            }

            return TypedResults.Ok();
        }
    }

    // Callers answer "not found" when this is false, so that order numbers can't be probed.
    private static async Task<bool> CanAccessOrderAsync(int orderId, OrderServices services)
        => services.IdentityService.IsAdmin()
            || await services.Queries.IsOrderOwnedByAsync(orderId, services.IdentityService.GetUserIdentity());
}

// UserId, UserName, Buyer and each item's name and price are still accepted from existing clients, but ignored.
public record CreateOrderRequest(
    string UserId,
    string UserName,
    string City,
    string Street,
    string State,
    string Country,
    string ZipCode,
    string PaymentToken,
    string Buyer,
    List<BasketItem> Items);
