namespace ClickGest.Application.Features.Operations;

public sealed record SalesPoint(DateTime Period,decimal Net,decimal Total,decimal Collected,int Deliveries);
public sealed record SalesRanking(string Name,decimal Net);
public sealed record SalesDashboard(SalesPoint[] Points,SalesRanking[] TopProducts);
public sealed record ProductSalesRank(Guid ProductId,string Name,string? Sku,string? Category,string Unit,decimal Quantity,decimal Net);
public sealed record PaymentMethodTotal(string Method,decimal Amount,int Count);
public sealed record CommercialPaymentReport(PaymentMethodTotal[] Methods,decimal Outstanding);
public sealed record DashboardOrderCounts(int PeriodOrders,int PendingOrders);
public sealed record DashboardInventoryCounts(int LowStock,int Expiring,int Expired);
public sealed record ReportSummary(int PendingOrders,int ExpiringLots,decimal DeliveredTotal,decimal Collected,decimal Pending);
public sealed record ReportData(DocumentRow[] Documents,DocumentLineExport[] Lines,DocumentPaymentExport[] Payments,ManagementExportData? Management=null);
public sealed record ReportPaymentRow(Guid Id,string Reference,string Customer,string TaxId,decimal Amount,string Method,string? PaymentReference,DateTime CollectedAt);
public sealed record ManagementExportData(string Company,DateTime AsOf,ReportPaymentRow[] Payments,decimal Outstanding,StockProduct[] Stock,StockLot[] Lots,InventoryReceiptRow[] Receipts);
public sealed record DocumentLineExport(Guid DocumentId,DocumentLine Line,string Lots,Guid? ProductId=null);
public sealed record DocumentPaymentExport(Guid DocumentId,decimal Collected,decimal Pending,string Methods,bool Returned);
