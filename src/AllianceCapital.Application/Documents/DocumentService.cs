using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Documents;

public sealed record DocumentInput(string Name,string FileName,long? ClientId,long? MotorcycleId,long? ContractId,bool HandedOver,DateOnly? HandedOverDate,string? Notes);
public sealed record DocumentRecord(long Id,string Name,string FileName,long? ClientId,long? MotorcycleId,long? ContractId,string Association,bool HandedOver,DateOnly? HandedOverDate,string? Notes,long SizeBytes);
public sealed record DocumentPreview(byte[] Png,int Pages,int Page);
public enum HandoverKind { TemporaryPlate, DepositReceipt, FinalPlate }
public sealed record DocumentHandover(long ContractId, HandoverKind Kind, DateOnly Date);
public interface IDocumentRepository
{
    IReadOnlyList<DocumentHandover> Handovers(long contractId);
    void SaveHandovers(long contractId, IReadOnlyDictionary<HandoverKind,DateOnly?> dates, long actorId);
    DocumentRecord Import(DocumentInput input,byte[] content,long actorId);
    IReadOnlyList<DocumentRecord> List(string search);
    (string FileName,byte[] Content) Read(long id);
    void UpdateStatus(long id,bool handedOver,DateOnly? date,string? notes,long actorId);
}
public interface IDocumentRenderer
{
    void Validate(string fileName,byte[] content);
    DocumentPreview Render(string fileName,byte[] content,int page);
}
public sealed class DocumentService(IDocumentRepository repository,IDocumentRenderer renderer,SessionService sessions)
{
    public const int MaximumBytes=20*1024*1024;
    public static void ValidateContentLength(long length)
    {
        if(length<=0||length>MaximumBytes)throw new ArgumentException("Le fichier doit contenir entre 1 octet et 20 Mo.");
    }
    public static DocumentInput ValidateMetadata(DocumentInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if(string.IsNullOrWhiteSpace(input.Name)||input.Name.Trim().Length>200)throw new ArgumentException("Le nom du document est obligatoire (200 caractères maximum).");
        if(string.IsNullOrWhiteSpace(input.FileName)||input.FileName.Length>255||input.FileName!=Path.GetFileName(input.FileName)||input.FileName.Contains('/')||input.FileName.Contains('\\'))
            throw new ArgumentException("Nom de fichier invalide (255 caractères maximum, sans chemin).");
        if(input.ClientId is <=0||input.MotorcycleId is <=0||input.ContractId is <=0 ||
           (input.ClientId.HasValue?1:0)+(input.MotorcycleId.HasValue?1:0)+(input.ContractId.HasValue?1:0)!=1)
            throw new ArgumentException("Sélectionnez une seule association valide : client, moto ou contrat.");
        if(input.Notes?.Length>2000)throw new ArgumentException("Observation : 2000 caractères maximum.");
        if(!input.HandedOver && input.HandedOverDate.HasValue)throw new ArgumentException("La date de remise suppose un document remis.");
        var extension=Path.GetExtension(input.FileName).ToLowerInvariant();
        if(extension is not (".pdf" or ".jpg" or ".jpeg" or ".png"))throw new ArgumentException("Seuls les fichiers PDF, JPG, JPEG et PNG sont acceptés.");
        return input with {Name=input.Name.Trim(),Notes=input.Notes?.Trim()};
    }
    public DocumentRecord Import(string token,DocumentInput input,byte[] content)
    {
        var actor=sessions.RequireDaily(token);ArgumentNullException.ThrowIfNull(input);ArgumentNullException.ThrowIfNull(content);
        input=ValidateMetadata(input);
        ValidateContentLength(content.LongLength);
        byte[] copy=content.ToArray();
        renderer.Validate(input.FileName,copy);
        return repository.Import(input with {Name=input.Name.Trim(),Notes=input.Notes?.Trim()},copy,actor.Id);
    }
    public IReadOnlyList<DocumentRecord> List(string token,string? search){sessions.RequireDaily(token);return repository.List((search??"").Trim());}
    public void UpdateStatus(string token,long id,bool handedOver,DateOnly? date,string? notes)
    {
        var actor=sessions.RequireDaily(token);if(id<=0||(!handedOver&&date.HasValue)||notes?.Length>2000)throw new ArgumentException("Statut, date ou observation invalide.");
        repository.UpdateStatus(id,handedOver,date,notes?.Trim(),actor.Id);
    }
    public IReadOnlyList<DocumentHandover> Handovers(string token,long contractId)
    {
        sessions.RequireDaily(token);
        return repository.Handovers(contractId);
    }

    public void SaveHandovers(string token,long contractId,IReadOnlyDictionary<HandoverKind,DateOnly?> dates)
    {
        var actor = sessions.RequireDaily(token);
        if (contractId <= 0 || dates.Keys.Any(kind=>!Enum.IsDefined(kind)) ||
            dates.Values.Any(date=>date > DateOnly.FromDateTime(DateTime.Today)))
            throw new ArgumentException("Sélectionnez un contrat et des dates de remise effectives.");
        repository.SaveHandovers(contractId,dates,actor.Id);
    }

    public DocumentPreview Preview(string token,long id,int page=0){sessions.RequireDaily(token);if(id<=0||page<0)throw new ArgumentOutOfRangeException();var d=repository.Read(id);return renderer.Render(d.FileName,d.Content,page);}
}
