using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Librory.Api.Tests;

public sealed class MemberLanguageTests
{
    private const string LanguagePath = "/api/family/current/language";

    [Fact]
    public async Task Any_member_can_save_their_own_language_without_changing_anyone_else()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient();
        var bob = await LoginAsync(client, "Bob");
        var alice = await LoginAsync(client, "Alice");
        await UpdateMemberAsync(factory, alice.MemberId, x => x.Role, MemberRole.Member);

        var response = await client.PutAsJsonAsync(LanguagePath, new { preferredLanguage = 1 });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var current = await client.GetFromJsonAsync<CurrentFamilyResponse>("/api/family/current");
        Assert.Equal(PreferredLanguage.Chinese, current!.PreferredLanguage);
        var members = await client.GetFromJsonAsync<FamilyMemberResponse[]>("/api/family/current/members");
        Assert.Equal(PreferredLanguage.English, members!.Single(x => x.MemberId == bob.MemberId).PreferredLanguage);
    }

    [Fact]
    public async Task Rejects_invalid_values_and_callers_who_are_not_active_members()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(LanguagePath, new { preferredLanguage = 1 })).StatusCode);

        var alice = await LoginAsync(client, "Alice");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(LanguagePath, new { preferredLanguage = 7 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(LanguagePath, new { })).StatusCode);

        await UpdateMemberAsync(factory, alice.MemberId, x => x.IsActive, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(LanguagePath, new { preferredLanguage = 1 })).StatusCode);
    }

    [Fact]
    public async Task Book_details_use_the_saved_language_and_fall_back_to_english()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient();
        var alice = await LoginAsync(client, "Alice");
        Guid copyId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
            var family = await db.Families.Include(x => x.Members).SingleAsync(x => x.Id == alice.FamilyId);
            var work = BookWork.Create("Matilda", "Roald Dahl");
            work.Summary = new LocalizedText("A clever girl.", "一个聪明的女孩。");
            var edition = work.AddEdition("9780142410370", "Paperback", 1988);
            edition.Subtitle = new LocalizedText("A novel");
            var copy = BookCopy.Create(edition, family, family.Members.Single());
            db.BookWorks.Add(work);
            db.BookCopies.Add(copy);
            await db.SaveChangesAsync();
            copyId = copy.Id;
        }

        var path = $"/api/family/current/book-copies/{copyId}";
        Assert.Equal("A clever girl.", (await client.GetFromJsonAsync<BookCopyDetailResponse>(path))!.Summary);

        (await client.PutAsJsonAsync(LanguagePath, new { preferredLanguage = 1 })).EnsureSuccessStatusCode();

        var chinese = await client.GetFromJsonAsync<BookCopyDetailResponse>(path);
        Assert.Equal("一个聪明的女孩。", chinese!.Summary);
        Assert.Equal("A novel", chinese.Subtitle);
    }

    private static async Task<DevLoginResponse> LoginAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/dev/auth/login", new DevLoginRequest("Language Family", name));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DevLoginResponse>())!;
    }

    private static async Task UpdateMemberAsync<T>(
        ApiFactory factory,
        Guid memberId,
        System.Linq.Expressions.Expression<Func<Member, T>> property,
        T value)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        await db.Members.Where(x => x.Id == memberId)
            .ExecuteUpdateAsync(update => update.SetProperty(property, value));
    }
}
