using System.Text.Json;
using Xunit;

namespace KeyMouseFactory.Tests;

public class RecordStoreTests
{
    [Fact]
    public void NullScreenIsFilledSoReplayCanReadDimensions()
    {
        // 回放直接读 profile.Screen.W：JSON 里显式 "screen":null 会绕过属性初始化器，
        // 过去在 Load 后仍是 null，一点回放就 NullReferenceException。
        var list = RecordStore.SanitizeProfiles(new List<RecordProfile>
        {
            new() { Id = "a", Screen = null! }
        });

        var p = Assert.Single(list);
        Assert.NotNull(p.Screen);
        Assert.Equal(0, p.Screen.W); // 0 表示"录制时未记录尺寸"，回放会跳过分辨率提示
        _ = p.Screen.W + p.Screen.H; // 不再抛
    }

    [Fact]
    public void NullPointsAndEmptyIdAreFilled()
    {
        var list = RecordStore.SanitizeProfiles(new List<RecordProfile>
        {
            new() { Points = null!, Id = "" }
        });

        var p = Assert.Single(list);
        Assert.Empty(p.Points);
        Assert.False(string.IsNullOrEmpty(p.Id));
        Assert.Equal(8, p.Id.Length);
    }

    [Fact]
    public void NullProfileEntriesAreDropped()
    {
        var list = RecordStore.SanitizeProfiles(new List<RecordProfile>
        {
            null!, new() { Id = "keep" }, null!
        });

        var p = Assert.Single(list);
        Assert.Equal("keep", p.Id);
    }

    [Fact]
    public void OverLimitProfilesAreTruncated()
    {
        var source = Enumerable.Range(0, RecordStore.MaxProfiles + 5)
            .Select(i => new RecordProfile { Id = "p" + i }).ToList();

        var list = RecordStore.SanitizeProfiles(source);

        Assert.Equal(RecordStore.MaxProfiles, list.Count);
        Assert.Equal("p0", list[0].Id);
    }

    [Fact]
    public void ValidProfilesAreKeptIntact()
    {
        var screen = new RecordScreen { X = -1920, Y = 0, W = 3840, H = 1080 };
        var source = new List<RecordProfile>
        {
            new() { Id = "x", Name = "方案A", Screen = screen,
                    Points = new List<RecordPoint> { new() { T = 12, K = 1, X = 5, Y = 6 } } }
        };

        var p = Assert.Single(RecordStore.SanitizeProfiles(source));

        Assert.Equal("x", p.Id);
        Assert.Equal("方案A", p.Name);
        Assert.Equal(-1920, p.Screen.X);
        Assert.Equal(3840, p.Screen.W);
        var pt = Assert.Single(p.Points);
        Assert.Equal((12, 1, 5, 6), (pt.T, pt.K, pt.X, pt.Y));
    }

    [Fact]
    public void KeyboardPointRoundTripsWithVk()
    {
        // 键盘点靠 V 存 VK：写出去要带 v 字段，读回来保留，鼠标点的 V 保持 0
        var profile = new RecordProfile
        {
            Id = "kb",
            Points = new List<RecordPoint>
            {
                new() { T = 10, K = RecordKind.Move, X = 100, Y = 200 },
                new() { T = 20, K = RecordKind.KeyDown, V = 0x41 },
                new() { T = 80, K = RecordKind.KeyUp, V = 0x41 }
            }
        };

        string json = JsonSerializer.Serialize(new RecordFile { Profiles = new() { profile } });
        Assert.Contains("\"v\":65", json);
        Assert.Contains("\"version\":2", json);

        var file = JsonSerializer.Deserialize<RecordFile>(json)!;
        var pts = Assert.Single(file.Profiles).Points;
        Assert.Equal(3, pts.Count);
        Assert.Equal(0, pts[0].V);
        Assert.Equal((RecordKind.KeyDown, 0x41), (pts[1].K, pts[1].V));
        Assert.Equal((RecordKind.KeyUp, 0x41), (pts[2].K, pts[2].V));
    }

    [Fact]
    public void VersionOneFileWithoutVFieldStillLoads()
    {
        // 旧方案没有键盘点，也没有 v 字段：反序列化应把 V 留 0，回放只读 T/K/X/Y 照常工作
        const string json = """
            {"version":1,"profiles":[{"id":"old","name":"旧方案","createdUtc":"2026-11-01T00:00:00Z",
            "durationMs":100,"screen":{"x":0,"y":0,"w":1920,"h":1080},
            "points":[{"t":0,"k":0,"x":10,"y":20},{"t":50,"k":1,"x":10,"y":20}]}]}
            """;

        var file = JsonSerializer.Deserialize<RecordFile>(json)!;
        var pts = Assert.Single(file.Profiles).Points;
        Assert.Equal(2, pts.Count);
        Assert.All(pts, p => Assert.Equal(0, p.V));
        Assert.Equal((0, 10, 20), (pts[0].K, pts[0].X, pts[0].Y));
    }
}
