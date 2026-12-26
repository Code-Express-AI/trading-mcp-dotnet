using System.Text.RegularExpressions;
using Bogus;
using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// Bogus supplies realistic UK names. It has its own seeded random source, so names stay the same
// for a given seed even if the other generators change.
internal static class ClientGenerator
{
    public static List<Client> Generate(int seed, int count, DateTime firstTradingDay)
    {
        var faker = new Faker("en_GB") { Random = new Randomizer(seed) };
        return Enumerable.Range(1, count).Select(id => CreateClient(faker, id, firstTradingDay)).ToList();
    }

    private static Client CreateClient(Faker faker, int id, DateTime firstTradingDay)
    {
        var firstName = faker.Name.FirstName();
        var lastName = faker.Name.LastName();

        // Only the planted client may have a planted name, so a search for "John Smith" finds one client.
        while (ExampleClients.IsName(firstName, lastName))
        {
            (firstName, lastName) = (faker.Name.FirstName(), faker.Name.LastName());
        }

        // The only Thompsons are the example clients, so a search for "Thompson" always finds the same people.
        if (lastName == ExampleClients.ThompsonLastName)
        {
            lastName = "Tompkins";
        }

        var country = faker.PickRandom<string>(SeedData.Countries);
        var riskProfile = faker.PickRandom<string>(SeedData.RiskProfiles);
        // Clients joined between a month and about four years before the data starts.
        var joinedDaysBeforeData = faker.Random.Int(30, 1500);

        // Replaced after Bogus has picked its values, so every other client stays the same.
        if (ExampleClients.ById.TryGetValue(id, out var example))
        {
            (firstName, lastName, country, riskProfile, joinedDaysBeforeData) =
                (example.FirstName, example.LastName, example.Country, example.RiskProfile, example.JoinedDaysBeforeData);
        }

        var emailName = Regex.Replace($"{firstName}.{lastName}".ToLowerInvariant(), "[^a-z.]", "");

        return new Client(
            Id: id,
            FullName: $"{firstName} {lastName}",
            Email: $"{emailName}@example.com",
            Country: country,
            RiskProfile: riskProfile,
            CreatedOn: firstTradingDay.AddDays(-joinedDaysBeforeData));
    }
}
