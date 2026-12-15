namespace eShop.Ordering.API.Application.Queries;

public interface IOrderQueries
{
    Task<Order> GetOrderAsync(int id);

    Task<bool> IsOrderOwnedByAsync(int id, string userId);

    Task<IEnumerable<OrderSummary>> GetOrdersFromUserAsync(string userId);

}
