using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

internal sealed class GearDashboard : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly string _prefix = "/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "/";
    private readonly ItemIconService _icons = new();
    private readonly SemaphoreSlim _renderLock = new(1, 1);
    private volatile Snapshot? _snapshot;
    private sealed record Snapshot(Guid Version, Task<byte[]> Data);
    private sealed record Guide(Guid Id, string Name, IReadOnlyList<BuildVariant> Variants);

    public GearDashboard()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [], ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(IPAddress.Loopback, 0);
        });
        _app = builder.Build();
        _app.Run(RespondAsync);
    }

    public async Task<string> StartAsync()
    {
        if (_app.Urls.Count == 0) await _app.StartAsync();
        return _app.Urls.Single().TrimEnd('/') + _prefix;
    }

    public void Refresh(IEnumerable<BuildRegistration> builds, AppSettings settings, EquippedGear equipment)
    {
        var guides = builds.Where(b => b.Variants.Count > 0).Select(b => new Guide(b.Id, b.Name, b.Variants)).ToArray();
        var saved = equipment.Read();
        var active = new { build = settings.ActiveBuildId, variant = settings.ActiveVariantId };
        _snapshot = new Snapshot(Guid.NewGuid(), Task.Run(async () =>
        {
            await _renderLock.WaitAsync();
            try
            {
                var result = new List<object>();
                foreach (var guide in guides)
                {
                    var variants = new List<object>();
                    foreach (var variant in guide.Variants)
                    {
                        var slots = new List<object>();
                        foreach (var reference in variant.ReferenceGear)
                        {
                            var entry = saved.GetValueOrDefault(reference.Slot);
                            var item = entry?.Item;
                            var priorities = ItemAnalysis.CompareSlot(item, reference);
                            var rows = priorities.Select(p => new
                            {
                                attribute = p.Attribute ?? p.Label,
                                target = p.Target ?? "Yes",
                                actual = item is null || !p.IsMatch ? "—" : p.Actual ?? (p.Target is null ? "Yes" : "See details"),
                                state = p.Informational ? "info" : item is null ? "n" : !p.IsMatch ? "r" : p.Below ? "y" : "g",
                                detail = item is null ? p.Label : $"{p.Label} · {p.Evidence}"
                            });
                            slots.Add(new
                            {
                                reference.Slot, reference.WeaponSet, reference.Name, reference.IsUnique,
                                icon = await _icons.GetUrlAsync(reference.IsUnique ? null : reference.Name,
                                    reference.IsUnique ? reference.Name : null, CancellationToken.None),
                                equipped = item?.Name, entry?.SavedAt,
                                equippedIcon = await _icons.GetUrlAsync(item?.BaseType, item?.UniqueName, CancellationToken.None),
                                rows
                            });
                        }
                        variants.Add(new { variant.Id, variant.Name, slots });
                    }
                    result.Add(new { guide.Id, guide.Name, variants });
                }
                return JsonSerializer.SerializeToUtf8Bytes(new { active, builds = result }, JsonSerializerOptions.Web);
            }
            finally { _renderLock.Release(); }
        }));
    }

    private async Task RespondAsync(HttpContext context)
    {
        var request = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src https://web.poecdn.com; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
        var path = request.Path.Value ?? "";
        if (!HttpMethods.IsGet(request.Method) || request.Host.Host != "127.0.0.1" ||
            request.Host.Port != context.Connection.LocalPort || !path.StartsWith(_prefix, StringComparison.Ordinal))
        {
            response.StatusCode = 404;
            return;
        }
        var file = path[_prefix.Length..];
        if (file == "gear" && _snapshot is { } snapshot)
        {
            var tag = $"\"{snapshot.Version}\"";
            if (request.Headers.IfNoneMatch == tag)
            {
                response.StatusCode = 304;
                return;
            }
            var bytes = await snapshot.Data;
            response.Headers.ETag = tag;
            response.ContentType = "application/json";
            await response.Body.WriteAsync(bytes, context.RequestAborted);
            return;
        }
        if (file == "") file = "index.html";
        response.ContentType = file switch
        {
            "index.html" => "text/html; charset=utf-8",
            "gear.css" => "text/css",
            "gear.js" => "text/javascript; charset=utf-8",
            _ => null
        };
        if (response.ContentType is null)
        {
            response.StatusCode = 404;
            return;
        }
        using var resource = typeof(GearDashboard).Assembly.GetManifestResourceStream("Poe2BuildSync.Dashboard." + file);
        await resource!.CopyToAsync(response.Body, context.RequestAborted);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
