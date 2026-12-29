using MimeduAz.Contracts.Carts;

namespace MimeduAz.Application.Services;

public interface ICartService
{
    Task<CartDto> GetAsync(CancellationToken ct);
    Task<CartDto> AddItemAsync(AddCartItemRequest request, CancellationToken ct);
    /// <summary>Kitabın sayını dəyişir.</summary>
    Task<CartDto> SetQuantityAsync(Guid cartItemId, int quantity, CancellationToken ct);
    Task<CartDto> RemoveItemAsync(Guid cartItemId, CancellationToken ct);
}
