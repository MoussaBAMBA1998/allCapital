using AllianceCapital.Application.Clients;

namespace AllianceCapital.Infrastructure.Tests;

internal static class ClientFixture
{
    internal static ClientPhoto Photo => new(".png",Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGD4DwABBAEAX+XDSwAAAABJRU5ErkJggg=="));
}
