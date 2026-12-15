namespace eShop.Ordering.API.Infrastructure.Services;

public class CatalogService(HttpClient httpClient) : ICatalogService
{
    public async Task<IReadOnlyList<CatalogProduct>> GetProductsAsync(IEnumerable<int> ids)
        => await httpClient.GetFromJsonAsync<List<CatalogProduct>>(
            $"api/catalog/items/by?api-version=2.0&ids={string.Join("&ids=", ids)}");
}
