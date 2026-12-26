using Librory.Application.Scanning;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Librory.Infrastructure.Scanning;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Librory.Api.Tests;

public sealed class ScanCleanupTests
{
    [Fact]
    public async Task Cleanup_deletes_expired_scan_sessions_and_their_temp_files()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
        });

        var bootstrapResponse = await client.PostAsync("/dev/bootstrap", content: null);
        Assert.True(bootstrapResponse.IsSuccessStatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var cleanup = scope.ServiceProvider.GetRequiredService<IScanSessionCleanupService>();
        var storageRoot = scope.ServiceProvider.GetRequiredService<LocalScanPhotoStorage>().RootDirectory;

        var family = await db.Families.SingleAsync();
        var tempFilePath = Path.Combine(storageRoot, $"{Guid.NewGuid():N}.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(tempFilePath)!);
        await File.WriteAllBytesAsync(tempFilePath, [0x01, 0x02, 0x03]);

        var session = ScanSession.Create(family, tempFilePath, TimeSpan.FromMinutes(1));
        db.ScanSessions.Add(session);
        await db.SaveChangesAsync();

        db.Entry(session).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();

        var deleted = await cleanup.DeleteExpiredTemporaryScanDataAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Equal(1, deleted);
        Assert.Empty(await db.ScanSessions.ToListAsync());
        Assert.False(File.Exists(tempFilePath));
    }

    [Fact]
    public async Task Cleanup_keeps_files_outside_the_scan_storage_folder()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient();
        (await client.PostAsync("/dev/bootstrap", content: null)).EnsureSuccessStatusCode();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var cleanup = scope.ServiceProvider.GetRequiredService<IScanSessionCleanupService>();
        var storageRoot = scope.ServiceProvider.GetRequiredService<LocalScanPhotoStorage>().RootDirectory;

        var outsidePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(outsidePath, [0x01]);
        try
        {
            var family = await db.Families.SingleAsync();
            foreach (var path in new[] { outsidePath, Path.Combine(storageRoot, Path.GetRelativePath(storageRoot, outsidePath)) })
            {
                var session = ScanSession.Create(family, path, TimeSpan.FromMinutes(1));
                db.ScanSessions.Add(session);
                db.Entry(session).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddDays(-1);
            }
            await db.SaveChangesAsync();

            var deleted = await cleanup.DeleteExpiredTemporaryScanDataAsync(DateTimeOffset.UtcNow, CancellationToken.None);

            Assert.Equal(2, deleted);
            Assert.Empty(await db.ScanSessions.ToListAsync());
            Assert.True(File.Exists(outsidePath));
        }
        finally
        {
            File.Delete(outsidePath);
        }
    }

    [Fact]
    public async Task Cleanup_hosted_service_is_registered_in_the_api_container()
    {
        await using var factory = await ApiFactory.CreateAsync();

        using var scope = factory.Services.CreateScope();
        var hostedServices = scope.ServiceProvider.GetServices<IHostedService>().OfType<ScanCleanupHostedService>().ToList();

        Assert.Single(hostedServices);
    }
}
