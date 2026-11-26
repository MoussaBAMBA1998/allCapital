using System.Globalization;
using PhoneNumbers;

namespace AllianceCapital.Application.Clients;

/// <summary>Numbering-plan validation, not proof that a subscriber exists or is reachable.</summary>
public static class InternationalTelephone
{
    public sealed record Country(string Region,string Name,int CallingCode,string Flag)
    {
        public override string ToString()=>$"{Flag} {Name} (+{CallingCode})";
    }
    private static readonly PhoneNumberUtil Util=PhoneNumberUtil.GetInstance();
    public static IReadOnlyList<Country> Countries { get; } = BuildCountries();
    private static IReadOnlyList<Country> BuildCountries()
    {
        var list = new List<Country>();
        foreach(var code in Util.GetSupportedRegions())
        {
            if(code.Length!=2 || !code.All(c=>c is >= 'A' and <= 'Z'))continue;
            string name;try{name=new RegionInfo(code).DisplayName;}catch(ArgumentException){name=code;}
            string flag=string.Concat(char.ConvertFromUtf32(0x1F1E6+code[0]-'A'),char.ConvertFromUtf32(0x1F1E6+code[1]-'A'));
            list.Add(new(code,code=="BF"?"Burkina Faso":name,Util.GetCountryCodeForRegion(code),flag));
        }
        return list.OrderByDescending(c=>c.Region=="BF").ThenBy(c=>c.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    public static string Normalize(string number,string region)
    {
        if(string.IsNullOrWhiteSpace(region) || !Util.GetSupportedRegions().Contains(region))throw new ArgumentException("Sélectionnez un pays valide.");
        if(string.IsNullOrWhiteSpace(number)||number.Length>80||number.Any(c=>!char.IsDigit(c)&&!char.IsWhiteSpace(c)&&c is not ('+' or '-' or '(' or ')' or '.' or '/')))
            throw new ArgumentException("Numéro de téléphone invalide pour le pays sélectionné.");
        try
        {
            var parsed=Util.Parse(number,region);
            if(parsed.HasExtension || !Util.IsValidNumberForRegion(parsed,region))throw new ArgumentException("Numéro de téléphone invalide pour le pays sélectionné.");
            return Util.Format(parsed,PhoneNumberFormat.E164);
        }
        catch(NumberParseException){throw new ArgumentException("Numéro de téléphone invalide pour le pays sélectionné.");}
    }
    public static string RegionForExisting(string number)
    {
        if(!number.TrimStart().StartsWith('+'))return "BF";
        try{var parsed=Util.Parse(number,null);var region=Util.GetRegionCodeForNumber(parsed);return region is not null && Util.GetSupportedRegions().Contains(region)?region:"BF";}
        catch(NumberParseException){return "BF";}
    }
}
