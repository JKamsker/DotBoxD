using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Plugins.LiveSettings;

public sealed class TypedViewRollbackContinuationTests
{
    [Fact]
    public async Task Rollback_refresh_continues_after_an_earlier_view_setter_throws()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        var first = installed.As<RollbackFailureSettings>();
        var second = installed.As<StableSettings>();
        var third = installed.As<UpdateFailureSettings>();
        first.Value.Fail = true;
        third.Value.Fail = true;

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await installed.ModifySettingsAsync(new Dictionary<string, object?> { ["MinDamage"] = 250 }));

        Assert.Equal(100, installed.Value.Get<int>("MinDamage"));
        Assert.Equal(100, second.Value.MinDamage);
    }

    private sealed class RollbackFailureSettings
    {
        private int _minDamage = 100;
        public bool Fail { get; set; }

        [LiveSetting]
        public int MinDamage
        {
            get => _minDamage;
            set
            {
                if (Fail && value == 100)
                { throw new InvalidOperationException("rollback failed"); }
                _minDamage = value;
            }
        }
    }

    private sealed class StableSettings
    {
        [LiveSetting]
        public int MinDamage { get; set; } = 100;
    }

    private sealed class UpdateFailureSettings
    {
        private int _minDamage = 100;
        public bool Fail { get; set; }

        [LiveSetting]
        public int MinDamage
        {
            get => _minDamage;
            set
            {
                if (Fail && value == 250)
                { throw new InvalidOperationException("update failed"); }
                _minDamage = value;
            }
        }
    }
}
