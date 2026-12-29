using App.Shared.Models.Operations;

namespace App.Shared.Services;

public static class LotStatusDisplay
{
    public sealed record State(string Label,string Tone,string Help);
    public static State Describe(StockLot lot)
    {
        if(lot.Blocked) return new("Bloqueado","cg-team-pill-ended","El lote está bloqueado manualmente por una incidencia. No puede utilizarse para nuevos pedidos hasta desbloquearlo.");
        if(lot.IsExpired) return new("Caducado","cg-team-pill-ended","La fecha de caducidad ha llegado o pasado. La mercancía permanece en existencias, pero no se puede reservar ni entregar.");
        if(!lot.ProductActive) return new("Producto archivado","cg-team-pill-ended","El producto está archivado y no se puede incluir en nuevos pedidos, aunque queden existencias.");
        if(!lot.ControlComplete) return new("Control incompleto","cg-team-pill-pending","Falta un código de lote o fecha de caducidad exigidos por la configuración del producto. No se puede reservar.");
        if(lot.OnHand<=0) return new("Agotado","cg-team-pill-ended","No quedan existencias físicas de este lote.");
        if(lot.Available<=0 && lot.Reserved>0) return new("Reservado","cg-team-pill-owner","Todas las unidades del lote están comprometidas con pedidos pendientes. No quedan unidades libres para nuevos pedidos.");
        if(lot.IsExpiring) return new("Próx. a caducar","cg-team-pill-pending","El lote caduca en los próximos 30 días. Las unidades no reservadas se pueden utilizar antes de la fecha de caducidad.");
        if(lot.Available>0) return new("Disponible","cg-team-pill-good","El lote no está bloqueado ni caducado, cumple los controles y dispone de unidades libres para nuevos pedidos.");
        return new("No disponible","cg-team-pill-ended","No hay unidades libres que cumplan las condiciones de disponibilidad.");
    }
}
