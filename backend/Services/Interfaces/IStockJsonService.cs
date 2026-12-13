using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface IStockJsonService
{
    Task<List<ProductStock>> GetAllAsync();
}
