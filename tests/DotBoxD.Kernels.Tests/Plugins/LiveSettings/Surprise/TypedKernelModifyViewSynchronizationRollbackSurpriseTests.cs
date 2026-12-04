using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Plugins.LiveSettings;

public sealed class TypedKernelModifyViewSynchronizationRollbackSurpriseTests
{
    [Fact]
    public async Task Failed_class_typed_modify_view_synchronization_does_not_commit_live_setting_values()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        var settings = installed.As<ThrowingSynchronizationSettings>();
        settings.Value.ThrowOnMinDamageSet = true;

        var exception = await Record.ExceptionAsync(async () =>
            await settings.ModifyAsync(state => state.MinDamage = 250).AsTask());

        var invalid = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains(nameof(ThrowingSynchronizationSettings.MinDamage), invalid.Message, StringComparison.Ordinal);
        Assert.Equal(100, settings.Value.MinDamage);
        Assert.Equal(100, installed.Value.Get<int>("MinDamage"));
    }

    [Fact]
    public async Task Class_typed_modify_commits_when_retained_view_synchronization_succeeds()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        var settings = installed.As<ThrowingSynchronizationSettings>();

        await settings.ModifyAsync(state => state.MinDamage = 250);

        Assert.Equal(250, settings.Value.MinDamage);
        Assert.Equal(250, installed.Value.Get<int>("MinDamage"));
    }

    [Fact]
    public async Task Failed_class_typed_modify_restores_retained_view_properties_changed_before_the_failure()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        var settings = installed.As<ThrowingSynchronizationSettings>();
        settings.Value.ThrowOnMinDamageSet = true;

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await settings.ModifyAsync(state =>
            {
                state.RetainedValue = 250;
                state.MinDamage = 250;
            }).AsTask());

        Assert.Equal(100, settings.Value.RetainedValue);
    }

    private sealed class ThrowingSynchronizationSettings
    {
        private int _minDamage = 100;
        private int _retainedValue = 100;

        public bool ThrowOnMinDamageSet { get; set; }

        [LiveSetting]
        public int RetainedValue
        {
            get => _retainedValue;
            set => _retainedValue = value;
        }

        [LiveSetting]
        public int MinDamage
        {
            get => _minDamage;
            set
            {
                if (ThrowOnMinDamageSet && value == 250)
                {
                    throw new InvalidOperationException("setter failed");
                }

                _minDamage = value;
            }
        }
    }
}
