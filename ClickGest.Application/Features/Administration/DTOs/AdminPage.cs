namespace ClickGest.Application.Features.Administration;

public sealed record AdminPage<T>(IReadOnlyList<T> Rows, int Total, int Overall);
