using System;
using System.Collections.Generic;

namespace CartService.Tests;

// Shared response shapes for deserializing cart API responses in tests.
internal sealed record CartDto(Guid Id, string CustomerId, int Version, long Subtotal, List<CartItemDto> Items);

internal sealed record CartItemDto(string ProductId, int Quantity, int UnitPrice, long LineTotal);
