namespace ClickGest.Application.Features.Operations;

public sealed record StockProduct(Guid Id,string Name,string? Sku,string? UnitCode,bool IsActive,bool RequiresLot,bool RequiresExpiry,decimal OnHand,decimal Reserved,decimal Available,decimal MinimumAvailable=0);

public sealed record StockLot(Guid Id,Guid ProductId,string ProductName,string LotCode,DateTime? ExpiresOn,bool Blocked,decimal OnHand,decimal Reserved,decimal Available,bool ControlComplete,bool IsExpired,bool IsExpiring,bool ProductActive,string? UnitCode=null);

public sealed record StockMovement(Guid Id,string ProductName,string LotCode,string Kind,decimal Quantity,string Reason,DateTime CreatedAt,DateTime? ExpiresOn=null);

public sealed record StockPage(string Warehouse,StockProduct[] Rows,int Total);

public sealed record InventoryPage(string Warehouse,StockProduct[] Products,StockLot[] Lots,StockMovement[] Movements,int Total);

public sealed record StockSettingsInput(Guid OperationId,Guid ProductId,bool RequiresLot,bool RequiresExpiry,decimal? MinimumAvailable=null);

public sealed record ReceiveInput(Guid OperationId,Guid ProductId,Guid? PresentationId,Guid SupplierId,decimal Quantity,string? LotCode,DateOnly? ExpiresOn,string? Reference);

public sealed record ReceiptLineInput(Guid ProductId,Guid? PresentationId,decimal Quantity,string? LotCode,DateOnly? ExpiresOn);

public sealed record ReceiptInput(Guid OperationId,Guid ReceiptId,int Version,Guid? SupplierId,string? Reference,ReceiptLineInput[] Lines,bool AllowRepeatedReference=false);

public sealed record ReceiptLine(ReceiptLineInput Input,string ProductName,string UnitCode,string? PresentationName,decimal Factor,decimal BaseQuantity,Guid? LotId=null);

public sealed record InventoryReceiptRow(Guid Id,string? SupplierName,string? Reference,string Status,int LineCount,int Version,DateTime UpdatedAt,DateTime? ConfirmedAt);

public sealed record InventoryReceiptDetails(InventoryReceiptRow Receipt,Guid? SupplierId,ReceiptLine[] Lines,bool AllowRepeatedReference);

public sealed record AdjustInput(Guid OperationId,Guid LotId,decimal Quantity,string? Reason);

public sealed record BlockLotInput(Guid OperationId,Guid LotId,bool Blocked,string? Reason);
