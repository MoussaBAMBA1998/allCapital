using System.Globalization;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Dashboard;

public sealed class SqliteDashboardRepository(Database database) : IDashboardRepository
{
    public DashboardData Read()
    {
        using var db=database.Open();
        using var tx=db.BeginTransaction(deferred:true);
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        List<T> Rows<T>(string sql,Func<SqliteDataReader,T> map)
        {
            cmd.CommandText=sql;
            using var reader=cmd.ExecuteReader();
            var rows=new List<T>();
            while(reader.Read()) rows.Add(map(reader));
            return rows;
        }
        var handovers=Rows("SELECT contract_id,kind FROM document_handovers",r=>(r.GetInt64(0),r.GetString(1))).ToHashSet();
        var contacts=Rows("SELECT id,phone1 FROM clients",r=>(r.GetInt64(0),r.GetString(1))).ToDictionary();
        var contracts=Rows(SqliteContractRepository.Select,r=>
        {
            var sale=SqliteContractRepository.Map(r);
            return new DashboardContract(sale,contacts[sale.ClientId],handovers.Contains((sale.Id,"TemporaryPlate")),
                handovers.Contains((sale.Id,"FinalPlate")),handovers.Contains((sale.Id,"DepositReceipt")));
        });
        var payments=Rows("""
            SELECT contract_id,reference,payment_date,amount,method FROM payments p
            WHERE NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)
            ORDER BY payment_date,p.id
            """,r=>new DashboardPayment(r.GetInt64(0),r.GetString(1),DateOnly.ParseExact(r.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt64(3),r.GetString(4)));
        var clients=Rows("""
            SELECT c.id,date(a.created,'localtime'),c.archived,c.first_name||' '||c.last_name,c.phone1 FROM clients c
            LEFT JOIN (SELECT entity_id,MIN(occurred_at) created FROM audit_events
            WHERE entity_type='Client' AND action='ClientCreated' GROUP BY entity_id) a ON a.entity_id=c.id
            """,r=>new DashboardClient(r.GetInt64(0),r.IsDBNull(1)?null:DateOnly.ParseExact(r.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetBoolean(2),r.GetString(3),r.GetString(4)));
        var bikes=Rows("SELECT id,status,brand||' '||model||' · '||chassis FROM motorcycles WHERE archived=0",
            r=>new DashboardBike(r.GetInt64(0),r.GetString(1),r.GetString(2)));
        cmd.CommandText="SELECT COUNT(*) FROM approval_requests WHERE status='Pending' AND kind IN ('PaymentCorrection','DeliveryCorrection')";
        int pending=Convert.ToInt32(cmd.ExecuteScalar());
        // Same eligibility as RefreshAndList, including unhandled reminders for closed installments.
        cmd.CommandText="""
            SELECT COUNT(*) FROM reminders r JOIN contracts c ON c.id=r.contract_id
            WHERE r.handled_at IS NULL AND (r.due_date IS NOT NULL OR c.delivery_date IS NOT NULL)
            """;
        int reminders=Convert.ToInt32(cmd.ExecuteScalar());
        tx.Commit();
        return new(contracts,payments,clients,bikes,pending,reminders);
    }
}
