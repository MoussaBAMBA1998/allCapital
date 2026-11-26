using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Persistence;

namespace AllianceCapital.Infrastructure.Stock;

public sealed class SqliteMotorcycleRepository(Database database) : IMotorcycleRepository
{
    public MotorcycleRecord Create(MotorcycleInput input, long actorId)
    {
        using var db = database.Open(); using var tx = db.BeginTransaction(deferred: false); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = """
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status,notes)
VALUES($brand,$model,$chassis,$price,$date,'Available',$notes); SELECT last_insert_rowid();
""";
        cmd.Parameters.AddWithValue("$brand",input.Brand); cmd.Parameters.AddWithValue("$model",input.Model); cmd.Parameters.AddWithValue("$chassis",input.Chassis);
        cmd.Parameters.AddWithValue("$price",input.ReferencePrice); cmd.Parameters.AddWithValue("$date",input.StockDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$notes",(object?)input.Notes ?? DBNull.Value);
        long id = (long)cmd.ExecuteScalar()!;
        cmd.Parameters.Clear(); cmd.CommandText = "INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'MotorcycleCreated','Motorcycle',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId); cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O")); cmd.Parameters.AddWithValue("$id",id);
        cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new { input.Chassis })); cmd.ExecuteNonQuery();
        tx.Commit(); return new(id,input,"Available");
    }
    public void Update(long id, MotorcycleInput input, long actorId)
    {
        using var db=database.Open(); using var tx=db.BeginTransaction(deferred:false); using var cmd=db.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="UPDATE motorcycles SET brand=$brand,model=$model,chassis=$chassis,reference_price=$price,stock_date=$date,notes=$notes WHERE id=$id AND archived=0";
        cmd.Parameters.AddWithValue("$brand",input.Brand); cmd.Parameters.AddWithValue("$model",input.Model); cmd.Parameters.AddWithValue("$chassis",input.Chassis);
        cmd.Parameters.AddWithValue("$price",input.ReferencePrice); cmd.Parameters.AddWithValue("$date",input.StockDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$notes",(object?)input.Notes ?? DBNull.Value); cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Moto introuvable ou archivée.");
        cmd.Parameters.Clear(); cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'MotorcycleUpdated','Motorcycle',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId); cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O")); cmd.Parameters.AddWithValue("$id",id); cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new { input.Chassis })); cmd.ExecuteNonQuery(); tx.Commit();
    }
    public IReadOnlyList<MotorcycleRecord> Search(string query)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
SELECT id,brand,model,chassis,reference_price,stock_date,notes,status FROM motorcycles
WHERE archived=0 AND (instr(lower(brand),lower($q))>0 OR instr(lower(model),lower($q))>0 OR instr(lower(chassis),lower($q))>0)
ORDER BY brand,model,id
""";
        cmd.Parameters.AddWithValue("$q",query); using var reader=cmd.ExecuteReader(); var results=new List<MotorcycleRecord>();
        while (reader.Read()) results.Add(new(reader.GetInt64(0),new(reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetInt64(4),DateOnly.ParseExact(reader.GetString(5),"yyyy-MM-dd",CultureInfo.InvariantCulture),reader.IsDBNull(6)?null:reader.GetString(6)),reader.GetString(7)));
        return results;
    }
}
