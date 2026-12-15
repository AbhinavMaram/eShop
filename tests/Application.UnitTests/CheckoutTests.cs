using System.Net;
using System.Security.Claims;
using System.Text;
using eShop.Basket.API.Grpc;
using eShop.WebApp.Services;
using eShop.WebAppComponents.Services;
using Grpc.Core;
using Microsoft.AspNetCore.Components.Authorization;
using BasketClient = eShop.Basket.API.Grpc.Basket.BasketClient;

namespace eShop.Application.UnitTests;

[TestClass]
public class CheckoutTests
{
    [TestMethod]
    public async Task RejectedOrderKeepsTheBasket()
    {
        var basketClient = CreateBasketClient();
        var basket = CreateBasketState(basketClient, HttpStatusCode.BadRequest);

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => basket.CheckoutAsync(CheckoutInfo()));

        Assert.IsFalse(BasketWasDeleted(basketClient));
    }

    [TestMethod]
    public async Task AcceptedOrderEmptiesTheBasket()
    {
        var basketClient = CreateBasketClient();
        var basket = CreateBasketState(basketClient, HttpStatusCode.OK);

        await basket.CheckoutAsync(CheckoutInfo());

        Assert.IsTrue(BasketWasDeleted(basketClient));
    }

    private static bool BasketWasDeleted(BasketClient client)
        => client.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(BasketClient.DeleteBasketAsync));

    private static BasketClient CreateBasketClient()
    {
        var client = Substitute.For<BasketClient>();
        var response = new CustomerBasketResponse();
        response.Items.Add(new eShop.Basket.API.Grpc.BasketItem { ProductId = 1, Quantity = 2 });
        client.GetBasketAsync(default!, default, default, default).ReturnsForAnyArgs(Call(response));
        client.DeleteBasketAsync(default!, default, default, default).ReturnsForAnyArgs(Call(new DeleteBasketResponse()));
        return client;
    }

    private static AsyncUnaryCall<T> Call<T>(T response)
        => new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });

    private static BasketState CreateBasketState(BasketClient basketClient, HttpStatusCode orderStatus)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1"), new Claim("name", "Alice")], "test"));
        var authentication = Substitute.For<AuthenticationStateProvider>();
        authentication.GetAuthenticationStateAsync().Returns(new AuthenticationState(user));

        const string catalog = """[{"id":1,"name":"Watch","description":"","price":10,"pictureUrl":"","catalogBrandId":1,"catalogTypeId":1}]""";
        return new BasketState(
            new BasketService(basketClient),
            new CatalogService(Http(HttpStatusCode.OK, catalog)),
            new OrderingService(Http(orderStatus, "")),
            authentication);
    }

    private static HttpClient Http(HttpStatusCode status, string body)
        => new(new StubHandler(status, body)) { BaseAddress = new Uri("http://service.test") };

    private static BasketCheckoutInfo CheckoutInfo()
        => new() { Street = "1 Main St", City = "Redmond", State = "WA", Country = "U.S.", ZipCode = "98052" };

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
