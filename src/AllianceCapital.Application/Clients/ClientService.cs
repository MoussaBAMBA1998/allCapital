using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Clients;

public sealed record ClientInput(string FirstName, string LastName, string Phone1, string Phone2, string Address,
    string WitnessFirstName, string WitnessLastName, string WitnessPhone1, string WitnessPhone2,
    string Phone1Region = "BF", string Phone2Region = "BF", string WitnessPhone1Region = "BF", string WitnessPhone2Region = "BF");
public sealed record ClientRecord(long Id, string Reference, ClientInput Details)
{
    // Display alias only: the historical reference and all database relationships stay unchanged.
    public string ShortReference => "CLI-" + Id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
    public string DisplayName => $"{Details.FirstName} {Details.LastName} — {ShortReference}";
}

public interface IClientRepository
{
    ClientRecord Create(ClientInput input, long actorId);
    void Update(long id, Func<ClientInput, ClientInput> validateAgainstCurrent, long actorId);
    IReadOnlyList<ClientRecord> Search(string search);
}

public sealed class ClientService(IClientRepository repository, SessionService sessions)
{
    public ClientRecord Create(string token, ClientInput input)
    {
        var actor = sessions.RequireDaily(token);
        return repository.Create(Validate(input), actor.Id);
    }
    public void Update(string token, long id, ClientInput input)
    {
        var actor = sessions.RequireDaily(token);
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        ArgumentNullException.ThrowIfNull(input);
        repository.Update(id, current => Validate(input, current), actor.Id);
    }
    public IReadOnlyList<ClientRecord> Search(string token, string? search)
    {
        sessions.RequireDaily(token);
        return repository.Search((search ?? "").Trim());
    }
    public static string ValidateName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200) throw new ArgumentException("Le nom est obligatoire (200 caractères maximum).");
        value=value.Trim();bool hasLetter=false;
        foreach(char c in value)
        {
            if(char.IsLetter(c)){hasLetter=true;continue;}
            var category=char.GetUnicodeCategory(c);
            if(char.IsWhiteSpace(c) || c is '\'' or '’' or '-' || category is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark)continue;
            throw new ArgumentException("Le nom peut contenir uniquement des lettres, espaces, apostrophes et traits d'union.");
        }
        if(!hasLetter)throw new ArgumentException("Le nom doit contenir des lettres.");return value;
    }
    private static ClientInput Validate(ClientInput input, ClientInput? current = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        string Required(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200) throw new ArgumentException("Tous les champs client et témoin sont obligatoires (200 caractères maximum).");
            return value.Trim();
        }
        string Phone(string value, string region, string? previous)
        {
            // Exact bytes of historical data must survive unrelated edits; never trust a
            // caller-supplied "original" value. The repository supplies current DB state under
            // the same write transaction used to update the record.
            if (previous is not null && string.Equals(value, previous, StringComparison.Ordinal)) return previous;
            return InternationalTelephone.Normalize(Required(value), region);
        }
        string Name(string value, string? previous) => previous is not null && string.Equals(value,previous,StringComparison.Ordinal) ? previous : ValidateName(value);
        return input with
        {
            FirstName=Name(input.FirstName,current?.FirstName), LastName=Name(input.LastName,current?.LastName), Address=Required(input.Address),
            WitnessFirstName=Name(input.WitnessFirstName,current?.WitnessFirstName), WitnessLastName=Name(input.WitnessLastName,current?.WitnessLastName),
            Phone1=Phone(input.Phone1,input.Phone1Region,current?.Phone1),
            Phone2=Phone(input.Phone2,input.Phone2Region,current?.Phone2),
            WitnessPhone1=Phone(input.WitnessPhone1,input.WitnessPhone1Region,current?.WitnessPhone1),
            WitnessPhone2=Phone(input.WitnessPhone2,input.WitnessPhone2Region,current?.WitnessPhone2)
        };
    }
}
