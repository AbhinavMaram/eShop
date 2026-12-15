namespace eShop.Ordering.API.Infrastructure.Services;

public interface ICatalogService
{
    /// <summary>Gets the products with the given ids. Products that don't exist are left out.</summary>
    Task<IReadOnlyList<CatalogProduct>> GetProductsAsync(IEnumerable<int> ids);
}

public record CatalogProduct(int Id, string Name, decimal Price);
