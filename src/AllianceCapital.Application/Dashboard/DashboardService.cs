using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Stock;

namespace AllianceCapital.Application.Dashboard;

public sealed record DashboardSummary(int Clients,int AvailableMotorcycles,int ActiveContracts,int PaidContracts,decimal RemainingAmount);

/// <summary>Presentation summary from existing authorized use cases; no reminder or financial rules are redefined here.</summary>
public sealed class DashboardService(ClientService clients,MotorcycleService motorcycles,ContractService contracts)
{
    public DashboardSummary GetSummary(string token)
    {
        var clientRows=clients.Search(token,"");
        var bikes=motorcycles.Search(token,"");
        var sales=contracts.Search(token,"");
        return new(clientRows.Count,bikes.Count(x=>x.Status=="Available"),sales.Count(x=>x.Status=="Actif"),
            sales.Count(x=>x.Status=="Soldé"),sales.Where(x=>!x.Cancelled).Sum(x=>(decimal)x.Remaining));
    }
}
