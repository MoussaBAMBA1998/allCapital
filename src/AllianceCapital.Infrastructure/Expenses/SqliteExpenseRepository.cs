using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Infrastructure.Persistence;

namespace AllianceCapital.Infrastructure.Expenses;

public sealed class SqliteExpenseRepository(Database database):IExpenseRepository
{
    public ExpenseRecord Create(ExpenseInput input,long actorId)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO expenses(expense_date,category,amount,description,motorcycle_id,contract_id) VALUES($date,$category,$amount,$description,$moto,$contract); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$date",input.Date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));cmd.Parameters.AddWithValue("$category",input.Category);cmd.Parameters.AddWithValue("$amount",input.Amount);cmd.Parameters.AddWithValue("$description",input.Description);
        cmd.Parameters.AddWithValue("$moto",(object?)input.MotorcycleId??DBNull.Value);cmd.Parameters.AddWithValue("$contract",(object?)input.ContractId??DBNull.Value);
        long id=(long)cmd.ExecuteScalar()!;cmd.Parameters.Clear();
        cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'ExpenseRecorded','Expense',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$id",id);
        cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new{input.Amount,input.Category}));cmd.ExecuteNonQuery();tx.Commit();return new(id,input);
    }
    public IReadOnlyList<ExpenseRecord> List()
    {
        using var db=database.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,expense_date,category,amount,description,motorcycle_id,contract_id FROM expenses e WHERE NOT EXISTS(SELECT 1 FROM expense_corrections x WHERE x.original_id=e.id) ORDER BY expense_date DESC,id DESC";
        using var r=cmd.ExecuteReader();var rows=new List<ExpenseRecord>();
        while(r.Read())rows.Add(new(r.GetInt64(0),new(DateOnly.ParseExact(r.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetString(2),r.GetInt64(3),r.GetString(4),r.IsDBNull(5)?null:r.GetInt64(5),r.IsDBNull(6)?null:r.GetInt64(6))));
        return rows;
    }
}
