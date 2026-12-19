using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.State;

namespace DotArena.Tests.Server.State;

public sealed class PerkCatalogTests
{
    [Fact]
    public void Only_valid_perks_are_accepted_and_approval_is_an_operator_decision()
    {
        var catalog = new PerkCatalog(["armor"]);

        var approved = catalog.Offer("perks",
        [
            new PerkDescriptor("armor", "Armor", "ok"),
            new PerkDescriptor("speedster", "Speedster", "ok"),
            new PerkDescriptor("Bad Id!", "x", "y"),
            new PerkDescriptor("long", new string('x', 41), "too long name")
        ]);

        Assert.Equal(1, approved);
        Assert.True(catalog.IsActive("armor"));
        Assert.False(catalog.IsActive("speedster"));   // offered, not approved
        Assert.Equal(["armor", "speedster"], catalog.All().Select(p => p.Perk.Id));

        catalog.SetApproved("speedster", approved: true);
        catalog.SetApproved("armor", approved: false);
        Assert.True(catalog.IsActive("speedster"));
        Assert.False(catalog.IsActive("armor"));
    }

    [Fact]
    public void A_perk_id_belongs_to_the_first_plugin_that_offers_it()
    {
        var catalog = new PerkCatalog(["*"]);
        catalog.Offer("perks", [new PerkDescriptor("armor", "Armor", "")]);

        Assert.Equal(0, catalog.Offer("intruder", [new PerkDescriptor("armor", "Fake armor", "")]));
        Assert.True(catalog.IsOwnedBy("armor", "perks"));
        Assert.False(catalog.IsOwnedBy("armor", "intruder"));
    }

    [Fact]
    public void A_stopped_plugins_perk_ids_cannot_be_taken_over()
    {
        var catalog = new PerkCatalog(["*"]);
        catalog.Offer("perks", [new PerkDescriptor("armor", "Armor", "")]);
        catalog.RemoveOwner("perks");   // stopped, crashed, quarantined or restarting

        Assert.Equal(0, catalog.Offer("intruder", [new PerkDescriptor("armor", "Fake armor", "")]));
        Assert.Null(catalog.OwnerOf("armor"));
        Assert.Equal(1, catalog.Offer("perks", [new PerkDescriptor("armor", "Armor", "")]));
    }

    [Fact]
    public void A_reserved_perk_id_can_only_be_offered_by_its_plugin()
    {
        var catalog = new PerkCatalog(["*"], [KeyValuePair.Create("armor", "perks")]);

        Assert.Equal(0, catalog.Offer("intruder", [new PerkDescriptor("armor", "Fake armor", "")]));
        Assert.Equal(1, catalog.Offer("perks", [new PerkDescriptor("armor", "Armor", "")]));
        Assert.True(catalog.IsOwnedBy("armor", "perks"));
    }

    [Fact]
    public void Removing_the_owner_deactivates_its_perks_and_bumps_the_version()
    {
        var catalog = new PerkCatalog(["*"]);
        catalog.Offer("perks", [new PerkDescriptor("armor", "Armor", "")]);
        var version = catalog.Version;

        catalog.RemoveOwner("perks");

        Assert.False(catalog.IsActive("armor"));
        Assert.Empty(catalog.Active());
        Assert.NotEqual(version, catalog.Version);
    }

    [Fact]
    public void Ui_panels_must_belong_to_an_owned_perk_and_pass_import_validation()
    {
        var catalog = new PerkCatalog(["*"]);
        var panels = new UiPanelRegistry(catalog);
        catalog.Offer("perks", [new PerkDescriptor("scanner", "Scanner", "")]);

        Assert.False(panels.Offer("bots", "scanner", "{}", out _));
        Assert.False(panels.Offer("perks", "scanner", "{ not json", out var error));
        Assert.NotNull(error);
        Assert.Null(panels.Find("scanner"));
    }

    // Every viewer installs a panel and runs its kernels each refresh, so a panel is checked the way a viewer uses it
    // before it is accepted, may only display, and cannot be swapped back and forth to make every viewer reinstall.
    [Fact]
    public async Task A_panel_must_only_display_install_cleanly_and_not_change_every_second()
    {
        var catalog = new PerkCatalog(["*"]);
        var panels = new UiPanelRegistry(catalog);
        catalog.Offer("perks", [new PerkDescriptor("scanner", "Scanner", "")]);
        var first = Json(b => b.Stack(b.Text("one")));
        var second = Json(b => b.Stack(b.Text("two")));

        Assert.Null(panels.Import("perks", "scanner", Json(b => b.Stack(b.Text("name:"), b.TextBox(b.State("")))), out var typed));
        Assert.NotNull(typed);
        Assert.Null(await DotArena.Server.Components.ViewerPanelSession.ProbeAsync(panels.Import("perks", "scanner", first, out _)!, default));

        Assert.True(panels.Offer("perks", "scanner", first, out _));
        var generation = panels.Find("scanner")!.Generation;
        Assert.True(panels.Offer("perks", "scanner", first, out _));
        Assert.False(panels.Offer("perks", "scanner", second, out var tooSoon));

        Assert.Contains("replaced", tooSoon, StringComparison.Ordinal);
        Assert.Equal(generation, panels.Find("scanner")!.Generation);

        static string Json(Func<DotBoxD.UI.Authoring.UiBuilder, DotBoxD.UI.Authoring.UiElement> render)
        {
            var builder = new DotBoxD.UI.Authoring.UiBuilder();
            return DotBoxD.UI.UiPackageJson.Export(builder.Build(render(builder)), new DotBoxD.UI.UiPolicy());
        }
    }

    [Fact]
    public void A_plugin_owns_at_most_32_perks_however_often_it_offers_new_ones()
    {
        var catalog = new PerkCatalog(["*"]);
        for (var batch = 0; batch < 5; batch++)
        {
            catalog.Offer("perks", [.. Enumerable.Range(0, 32).Select(i => new PerkDescriptor($"p{batch}-{i}", "P", ""))]);
        }

        Assert.Equal(32, catalog.All().Count);
        catalog.RemoveOwner("perks");
        Assert.Empty(catalog.All());

        // Claims outlive the session, so reconnecting does not reset the cap.
        Assert.Equal(0, catalog.Offer("perks", [new PerkDescriptor("fresh", "Fresh", "")]));
    }
}
