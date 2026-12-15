using System.Net;
using System.Text;
using System.Text.Json;
using Asp.Versioning;
using Asp.Versioning.Http;
using eShop.Ordering.API.Application.Commands;
using eShop.Ordering.API.Application.Models;
using eShop.Ordering.API.Application.Queries;
using Microsoft.AspNetCore.Mvc.Testing;

namespace eShop.Ordering.FunctionalTests;

public sealed class OrderingApiTests : IClassFixture<OrderingApiFixture>
{
    private readonly WebApplicationFactory<Program> _webApplicationFactory;
    private readonly HttpClient _httpClient;

    public OrderingApiTests(OrderingApiFixture fixture)
    {
        var handler = new ApiVersionHandler(new QueryStringApiVersionWriter(), new ApiVersion(1.0));

        _webApplicationFactory = fixture;
        _httpClient = _webApplicationFactory.CreateDefaultClient(handler);
    }

    [Fact]
    public async Task GetAllStoredOrdersWorks()
    {
        // Act
        var response = await _httpClient.GetAsync("api/orders", TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancelWithEmptyGuidFails()
    {
        // Act
        var content = new StringContent(BuildOrder(), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.Empty.ToString() } }
        };
        var response = await _httpClient.PutAsync("/api/orders/cancel", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CancelNonExistentOrderFails()
    {
        // Act
        var content = new StringContent(BuildOrder(), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.NewGuid().ToString() } }
        };
        var response = await _httpClient.PutAsync("api/orders/cancel", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ShipWithEmptyGuidFails()
    {
        // Act
        var content = new StringContent(BuildOrder(), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.Empty.ToString() } }
        };
        var response = await AsUser(AutoAuthorizeMiddleware.IDENTITY_ID, "Admin").PutAsync("api/orders/ship", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ShipNonExistentOrderFails()
    {
        // Act
        var content = new StringContent(BuildOrder(), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.NewGuid().ToString() } }
        };
        var response = await AsUser(AutoAuthorizeMiddleware.IDENTITY_ID, "Admin").PutAsync("api/orders/ship", content, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task GetStoredOrdersWithOrderId()
    {
        // Act
        var response = await _httpClient.GetAsync("api/orders/1", TestContext.Current.CancellationToken);
        var responseStatus = response.StatusCode;

        // Assert
        Assert.Equal("NotFound", responseStatus.ToString());
    }

    [Fact]
    public async Task AddNewEmptyOrder()
    {
        // Act
        var content = new StringContent(JsonSerializer.Serialize(new Order()), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.Empty.ToString() } }
        };
        var response = await _httpClient.PostAsync("api/orders", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AddNewOrder()
    {
        // Act
        var item = new BasketItem
        {
            Id = "1",
            ProductId = 12,
            ProductName = "Test",
            UnitPrice = 10,
            OldUnitPrice = 9,
            Quantity = 1,
            PictureUrl = null
        };
        var OrderRequest = new CreateOrderRequest("1", "TestUser", "Redmond", "1 Main St", "WA", "U.S.", "98052", "pm_test_123", null, new List<BasketItem> { item });
        var content = new StringContent(JsonSerializer.Serialize(OrderRequest), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.NewGuid().ToString() } }
        };
        var response = await _httpClient.PostAsync("api/orders", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task FailedOrderIsReportedAndRetryingItDoesNotLookLikeSuccess()
    {
        var customer = Guid.NewGuid().ToString();
        var client = AsUser(customer);
        var requestId = Guid.NewGuid();

        // A quantity of zero gets past validation and fails inside the order itself.
        var first = await PostOrderAsync(client, customer, requestId, quantity: 0);
        var retry = await PostOrderAsync(client, customer, requestId, quantity: 0);

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, retry.StatusCode);
        Assert.Empty(await GetOrdersAsync(client));
    }

    [Fact]
    public async Task CustomersCannotReachEachOthersOrders()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = Guid.NewGuid().ToString();
        var ownerClient = AsUser(owner);
        var otherClient = AsUser(Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, (await PostOrderAsync(ownerClient, owner, Guid.NewGuid())).StatusCode);
        var orderNumber = Assert.Single(await GetOrdersAsync(ownerClient)).OrderNumber;

        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"api/orders/{orderNumber}", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutOrderAsync(otherClient, "cancel", orderNumber)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutOrderAsync(otherClient, "ship", orderNumber)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutOrderAsync(ownerClient, "ship", orderNumber)).StatusCode);
        Assert.NotEqual("Cancelled", Assert.Single(await GetOrdersAsync(ownerClient)).Status);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync($"api/orders/{orderNumber}", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AsUser("admin", "Admin").GetAsync($"api/orders/{orderNumber}", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutOrderAsync(ownerClient, "cancel", orderNumber)).StatusCode);
        Assert.Equal("Cancelled", Assert.Single(await GetOrdersAsync(ownerClient)).Status);
    }

    [Fact]
    public async Task OrderUsesSignedInCustomerAndCatalogPrice()
    {
        var customer = Guid.NewGuid().ToString();
        var victim = Guid.NewGuid().ToString();

        // PostOrderAsync claims a name of "Test" and a price of 10. The catalog says otherwise.
        var response = await PostOrderAsync(AsUser(customer), victim, Guid.NewGuid(), quantity: 2);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await GetOrdersAsync(AsUser(victim)));
        var summary = Assert.Single(await GetOrdersAsync(AsUser(customer)));
        Assert.Equal(51, summary.Total);

        var order = JsonSerializer.Deserialize<Order>(await AsUser(customer).GetStringAsync(
            $"api/orders/{summary.OrderNumber}", TestContext.Current.CancellationToken), JsonSerializerOptions.Web);
        Assert.Equal("Catalog product 12", Assert.Single(order.OrderItems).ProductName);
    }

    [Fact]
    public async Task OrderForUnknownProductIsRejected()
    {
        var customer = Guid.NewGuid().ToString();

        var response = await PostOrderAsync(AsUser(customer), customer, Guid.NewGuid(), productId: 999);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await GetOrdersAsync(AsUser(customer)));
    }

    private HttpClient AsUser(string userId, string role = null)
    {
        var client = _webApplicationFactory.CreateDefaultClient(
            new ApiVersionHandler(new QueryStringApiVersionWriter(), new ApiVersion(1.0)));
        client.DefaultRequestHeaders.Add(AutoAuthorizeMiddleware.UserHeader, userId);
        if (role is not null)
        {
            client.DefaultRequestHeaders.Add(AutoAuthorizeMiddleware.RoleHeader, role);
        }
        return client;
    }

    private static async Task<OrderSummary[]> GetOrdersAsync(HttpClient client)
        => JsonSerializer.Deserialize<OrderSummary[]>(
            await client.GetStringAsync("api/orders", TestContext.Current.CancellationToken), JsonSerializerOptions.Web);

    private static Task<HttpResponseMessage> PostOrderAsync(HttpClient client, string userId, Guid requestId, int quantity = 1, int productId = 12)
    {
        var item = new BasketItem { Id = "1", ProductId = productId, ProductName = "Test", UnitPrice = 10, Quantity = quantity };
        return SendAsync(client, HttpMethod.Post, "api/orders", requestId,
            new CreateOrderRequest(userId, "TestUser", "Redmond", "1 Main St", "WA", "U.S.", "98052", "pm_test_123", userId, [item]));
    }

    private static Task<HttpResponseMessage> PutOrderAsync(HttpClient client, string action, int orderNumber)
        => SendAsync(client, HttpMethod.Put, $"api/orders/{action}", Guid.NewGuid(), new { OrderNumber = orderNumber });

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string uri, Guid requestId, object body)
        => client.SendAsync(new HttpRequestMessage(method, uri)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            Headers = { { "x-requestid", requestId.ToString() } }
        }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task PostDraftOrder()
    {
        // Act
        var item = new BasketItem
        {
            Id = "1",
            ProductId = 12,
            ProductName = "Test",
            UnitPrice = 10,
            OldUnitPrice = 9,
            Quantity = 1,
            PictureUrl = null
        };
        var bodyContent = new CustomerBasket("1", new List<BasketItem> { item });
        var content = new StringContent(JsonSerializer.Serialize(bodyContent), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.NewGuid().ToString() } }
        };
        var response = await _httpClient.PostAsync("api/orders/draft", content, TestContext.Current.CancellationToken);
        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrderDraftSucceeds()
    {
        var payload = FakeOrderDraftCommand();
        var content = new StringContent(JsonSerializer.Serialize(FakeOrderDraftCommand()), UTF8Encoding.UTF8, "application/json")
        {
            Headers = { { "x-requestid", Guid.NewGuid().ToString() } }
        };
        var response = await _httpClient.PostAsync("api/orders/draft", content, TestContext.Current.CancellationToken);

        var s = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var responseData = JsonSerializer.Deserialize<OrderDraftDTO>(s, new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(payload.Items.Count(), responseData.OrderItems.Count());
        Assert.Equal(payload.Items.Sum(o => o.Quantity * o.UnitPrice), responseData.Total);
        AssertThatOrderItemsAreTheSameAsRequestPayloadItems(payload, responseData);
    }

    private CreateOrderDraftCommand FakeOrderDraftCommand()
    {
        return new CreateOrderDraftCommand(
            BuyerId: Guid.NewGuid().ToString(),
            new List<BasketItem>()
            {
                new BasketItem()
                {
                    Id = Guid.NewGuid().ToString(),
                    ProductId = 1,
                    ProductName = "Test Product 1",
                    UnitPrice = 10.2m,
                    OldUnitPrice = 9.8m,
                    Quantity = 2,
                    PictureUrl = Guid.NewGuid().ToString(),
                }
            });
    }

    private static void AssertThatOrderItemsAreTheSameAsRequestPayloadItems(CreateOrderDraftCommand payload, OrderDraftDTO responseData)
    {
        // check that OrderItems contain all product Ids from the payload
        var payloadItemsProductIds = payload.Items.Select(x => x.ProductId);
        var orderItemsProductIds = responseData.OrderItems.Select(x => x.ProductId);
        Assert.All(orderItemsProductIds, orderItemProdId => payloadItemsProductIds.Contains(orderItemProdId));
        // TODO: might need to add more asserts in here
    }

    string BuildOrder()
    {
        var order = new
        {
            OrderNumber = "-1"
        };
        return JsonSerializer.Serialize(order);
    }
}
