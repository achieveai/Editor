using Microsoft.Playwright;
using Xunit;

namespace Editor.E2ETests;

/// <summary>
/// The editor's caret under Chromium's own keys, on the playground page the demo host serves
/// (<c>/editor-playground.html</c>, its script built by <c>Editor.Demo.csproj</c>). The browser unit tests cannot press a key:
/// a page script sends no trusted key, so there the landing of an arrow is given. Here Chromium moves the caret itself.
/// </summary>
[Collection(nameof(DemoHostCollection))]
public sealed class EditorKeyboardE2ETests(DemoHostFixture fixture)
{
    // A 1x1 PNG: the picture draws with no request.
    private const string Image = "![a](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==)";
    // The playground writes a data picture as a reference to its resource line at the file's end, labelled by its hash.
    private const string ImageId = "img-937101925-193047171";
    private const string Table = "| A | B |\n| --- | --- |\n| 1 | 2 |";

    // PR #229 review (thread at IslandTests.cs:166): ArrowRight twice from the end of Hello, pressed in Chromium,
    // goes past a drawn island alone in its paragraph (an image here), and a letter typed then takes a paragraph of
    // its own after it. Chromium puts that caret inside the island's zero-width space, which takes no key, and the
    // editor moves it back to the island's edge. Fails if the letter is lost, lands before the island or inside it.
    [Fact]
    [Trait("Priority", "P1")]
    public Task ArrowRight_past_a_drawn_island_then_a_letter_puts_the_letter_after_it() =>
        ArrowPastThenTypeAsync("Hello\n\n" + Image + "\n", "image",
            "Hello\n\n![a][" + ImageId + "]\n\nx\n\n<!-- resources -->\n[" + ImageId + "]: " + Image[5..^1]);

    // The same keys past a table alone in its paragraph: the letter goes after the table, in no cell. Defect this test
    // found: Chromium's own move of the second press put the caret into the first cell, and the letter typed there
    // ("| xA | B |"). Fails if the arrow beside a table is left to the browser (InputRouter.StepOverTable).
    [Fact]
    [Trait("Priority", "P1")]
    public Task ArrowRight_past_a_table_then_a_letter_puts_the_letter_after_it() =>
        ArrowPastThenTypeAsync("Hello\n\n" + Table + "\n", "table", "Hello\n\n" + Table + "\n\nx");

    // The grouped toolbar fits its width with the page's CSS: wide, every group shows all its commands and the gallery
    // its 4 styles; narrower, commands go into their group's ⋯ (Code first) and the bar never scrolls; narrower still,
    // it is the one-row toolbar, with no toggle back. Fails if a shrink step frees no width, a ⋯ stays hidden while it
    // holds a command, or the switch to the one-row toolbar comes too late (the bar overflows) or never.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task The_toolbar_gives_up_commands_to_its_dots_menus_then_turns_one_row_as_it_narrows()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var bar = page.Locator("[data-test=play-toolbar]");
        await Assertions.Expect(bar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ed-full"));
        await page.AddStyleTagAsync(new() { Content = "main { grid-template-columns: auto 1fr !important; }" });

        async Task<string> At(int width)
        {
            await page.EvaluateAsync("w => document.querySelector('[data-test=play-page]').style.width = w + 'px'", width);
            await page.WaitForTimeoutAsync(200);
            return await page.EvaluateAsync<string>(@"() => {
                const bar = document.querySelector('[data-test=play-toolbar]');
                const seen = el => el.offsetParent !== null;
                return (bar.classList.contains('ed-mini') ? 'mini' : 'full')
                    + ' tiles=' + [...bar.querySelectorAll('.ed-tile')].filter(seen).length
                    + ' dots=' + [...bar.querySelectorAll('.ed-dots')].filter(seen).map(e => e.dataset.test.slice(13)).join(',')
                    + ' fits=' + (bar.scrollWidth <= bar.clientWidth + 1); }");
        }

        Assert.Equal("full tiles=4 dots= fits=true", await At(1300));
        Assert.Equal("full tiles=3 dots=font,insert fits=true", await At(840));
        await bar.Locator("[data-test=toolbar-more-font]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=toolbar-menu] [data-for=toolbar-code]")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        Assert.Equal("mini tiles=0 dots= fits=true", await At(700));
        await Assertions.Expect(bar.Locator("[data-test=toolbar-mode]")).ToBeHiddenAsync();
        await Assertions.Expect(bar.Locator("[data-test=toolbar-more]")).ToBeVisibleAsync();
        Assert.Empty(errors);
    }

    // #273 review: Alt+F10 goes from the text to the toolbar's first command, as F10 goes to Word's ribbon; Tab walks the
    // bar to Numbering, Enter opens its library and picks 1. 2. 3., Esc goes back to the text, and there Tab and Shift+Tab still change the item's
    // level. Fails if the key reaches no visible command, Numbering cannot be run from the keys, Esc strands the focus in
    // the bar, or the key route takes Tab from the text.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Alt_F10_reaches_the_toolbar_runs_numbering_and_Esc_returns_to_the_text()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var box = page.Locator("[data-test=play-markdown]");
        await page.Locator("[data-test=play-clear]").ClickAsync();
        await page.Locator("[data-test=editor-play]").ClickAsync();
        await page.Keyboard.TypeAsync("Item");
        await Assertions.Expect(box).ToHaveValueAsync("Item");

        // PR #284 review: the key lands on the bar's first enabled command that shows: Undo (typing enabled it), not
        // Redo (still disabled) or any later one.
        await page.Keyboard.PressAsync("Alt+F10");
        Assert.Equal("toolbar-undo", await Active(page));
        Assert.True(await page.EvaluateAsync<bool>(@"() => {
            const a = document.activeElement;
            return !!a.closest('[data-test=play-toolbar]') && a.offsetParent !== null && a.getAttribute('aria-disabled') !== 'true'; }"), "Alt+F10 focuses a visible, enabled toolbar command");
        for (var i = 0; i < 80 && await Active(page) != "toolbar-list"; i++) await page.Keyboard.PressAsync("Tab");
        Assert.Equal("toolbar-list", await Active(page));

        // Numbering opens Word's Numbering Library, focus on its first tile; the arrows reach 1. 2. 3.
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator("[data-test=toolbar-list-item]").First).ToBeFocusedAsync();
        for (var i = 0; i < 10 && await page.EvaluateAsync<string>("() => document.activeElement.dataset.value ?? ''") != "number"; i++)
            await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync("1. Item");

        await page.Keyboard.PressAsync("Escape");
        Assert.True(await page.EvaluateAsync<bool>("() => !!document.activeElement.closest('[data-test=editor-play]')"), "Esc goes back to the text");
        // ... at the selection the text had: the caret right after "Item", so a typed letter lands there.
        await page.Keyboard.TypeAsync("X");
        await Assertions.Expect(box).ToHaveValueAsync("1. ItemX");
        await page.Keyboard.PressAsync("Backspace");
        await Assertions.Expect(box).ToHaveValueAsync("1. Item");
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(box).Not.ToHaveValueAsync("1. Item");
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(box).ToHaveValueAsync("1. Item");
        Assert.Empty(errors);
    }

    // #273 review: on the one-row toolbar Bullet Library sits in More; its line opens the library under More (its own ▾
    // is folded away), by mouse and by keys, and Esc in the library gives the focus back to More. Fails if the library
    // opens under a hidden button, the click that chose it closes it, or Esc drops the focus.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task More_opens_the_bullet_library_by_mouse_and_keys_and_Esc_returns_to_More()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        await page.AddStyleTagAsync(new() { Content = "main { grid-template-columns: auto 1fr !important; }" });
        await page.EvaluateAsync("() => document.querySelector('[data-test=play-page]').style.width = '700px'");
        var bar = page.Locator("[data-test=play-toolbar]");
        await Assertions.Expect(bar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ed-mini"));
        var box = page.Locator("[data-test=play-markdown]");
        await page.Locator("[data-test=play-clear]").ClickAsync();
        await page.Locator("[data-test=editor-play]").ClickAsync();
        await page.Keyboard.TypeAsync("Item");

        // By mouse: More, Bullet Library, Circle.
        await bar.Locator("[data-test=toolbar-more]").ClickAsync();
        await page.Locator("[data-test=toolbar-menu] [data-for=toolbar-bullets-menu]").ClickAsync();
        await page.Locator("[data-test=toolbar-bullet-item][data-value=circle]").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync("- Item <!-- list: circle -->");

        // By keys: Esc in the library goes back to More; then Square.
        await bar.Locator("[data-test=toolbar-more]").FocusAsync();
        async Task OpenLibrary()
        {
            await page.Keyboard.PressAsync("Enter");
            for (var i = 0; i < 40 && await page.EvaluateAsync<string>("() => document.activeElement.dataset.for ?? ''") != "toolbar-bullets-menu"; i++)
                await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(page.Locator("[data-test=toolbar-bullet-item]").First).ToBeFocusedAsync();
        }

        await OpenLibrary();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("[data-test=toolbar-bullet-item]")).ToHaveCountAsync(0);
        Assert.Equal("toolbar-more", await Active(page));
        await OpenLibrary();
        for (var i = 0; i < 10 && await page.EvaluateAsync<string>("() => document.activeElement.dataset.value ?? ''") != "square"; i++)
            await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync("- Item <!-- list: square -->");
        Assert.Empty(errors);
    }

    // Gautam 2026-12-13, "showcasing templated multi level lists": Multilevel List opens Word's library with the
    // caret's outline checked; a tile numbers every level of the list (not the numbered list touching it, which counts
    // from 1 again), Tab on a new item follows the outline, and the keys reach legal numbering too.
    // Fails if the tile sets one level, reaches the next list, the next list counts on, or Tab ignores the outline.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Multilevel_list_numbers_each_level_by_its_outline_and_Tab_follows_it()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("- One\n\n  - Two\n\n1. Next\n\n1. After");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await editor.GetByText("Two", new() { Exact = true }).ClickAsync();

        await page.Locator("[data-test=toolbar-multilevel]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=toolbar-multilevel-item][aria-checked=true]")).ToHaveAttributeAsync("data-value", "bullet");
        await page.Locator("[data-test=toolbar-multilevel-item][data-value='I. A. number a) i)']").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(
            @"^1\. One <!-- list: I\. -->\n\n  1\. Two <!-- list: A\. -->\n\n1\. Next\n\n1\. After$"));
        await Assertions.Expect(editor.Locator(":scope > p[data-restart]")).ToHaveTextAsync("Next");

        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.TypeAsync("Deep");
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"\n    1\. Deep\n\n1\. Next"));

        await page.Keyboard.PressAsync("Alt+F10");
        for (var i = 0; i < 80 && await Active(page) != "toolbar-multilevel"; i++) await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator("[data-test=toolbar-multilevel-item][aria-checked=true]")).ToHaveAttributeAsync("data-value", "I. A. number a) i)");
        for (var i = 0; i < 10 && await page.EvaluateAsync<string>("() => document.activeElement.dataset.value ?? ''") != "legal"; i++)
            await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(
            @"^1\. One <!-- list: legal -->\n\n  1\. Two <!-- list: legal -->\n\n    1\. Deep <!-- list: legal -->\n\n1\. Next"));

        // PR #284 review (thread at EditorKeyboardE2ETests.cs:200): the numbers Chromium paints. Fails if CSS loses the
        // next list's restart (3. 4.) or flattens Legal (1. 1. 1.), which data-restart and the Markdown alone miss.
        Assert.Equal("1. 1.1. 1.1.1. 1. 2.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));
        Assert.Empty(errors);
    }

    // PR #284 review (thread at awb.css:899): two Tabs on a Legal item take it one level in, under the item above, so no
    // marker names a parent no item holds; a real chain paints 1.1.1. Fails if the second Tab skips level 2 (1.0.1.).
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Legal_numbering_paints_no_parent_that_no_item_holds()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("1. A <!-- list: legal -->\n\n1. B <!-- list: legal -->");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await editor.GetByText("B", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(box).ToHaveValueAsync("1. A <!-- list: legal -->\n\n  1. B <!-- list: legal -->");
        Assert.Equal("1. 1.1.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));

        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.TypeAsync("C");
        await page.Keyboard.PressAsync("Tab");
        Assert.Equal("1. 1.1. 1.1.1.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));

        // PR #284 round 3 (thread at Commands.cs:529): Shift+Tab on the middle item takes the one below out with it, so
        // it paints 2.1., not the 1.0.1. of a level-3 item under a first-level one.
        await editor.GetByText("B", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(box).ToHaveValueAsync("1. A <!-- list: legal -->\n\n1. B <!-- list: legal -->\n\n  1. C <!-- list: legal -->");
        Assert.Equal("1. 2. 2.1.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));
        Assert.Empty(errors);
    }

    // PR #284 review round 3 (thread at Commands.cs:653): bullets made numbered above a numbered list stay a list of
    // their own: the next list still paints from 1, the file keeps its restart line, and Legal on the first list leaves
    // the next one alone. Fails if the lists join (1. 2. 3. 4., or Legal on both).
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Touching_lists_stay_apart_when_one_takes_the_others_numbering()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("- One\n\n- Two\n\n1. Next\n\n1. After");
        await page.Locator("[data-test=play-load]").ClickAsync();

        await editor.GetByText("One", new() { Exact = true }).ClickAsync();
        await page.Locator("[data-test=toolbar-list]").ClickAsync();
        await page.Locator("[data-test=toolbar-list-item][data-value=number]").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync("1. One\n\n1. Two\n\n<!-- list: restart -->\n1. Next\n\n1. After");
        Assert.Equal("1. 2. 1. 2.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));

        await editor.GetByText("One", new() { Exact = true }).ClickAsync();
        await page.Locator("[data-test=toolbar-multilevel]").ClickAsync();
        await page.Locator("[data-test=toolbar-multilevel-item][data-value=legal]").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync(
            "1. One <!-- list: legal -->\n\n1. Two <!-- list: legal -->\n\n<!-- list: restart -->\n1. Next\n\n1. After");
        Assert.Equal("1. 2. 1. 2.", await PaintedMarkersAsync(page, "[data-test=editor-play]"));
        Assert.Empty(errors);
    }

    // The list markers Chromium paints in the editor at selector, one per paragraph that has one, in order. A CSS counter
    // reaches no DOM API (getComputedStyle gives "counter(n1)"), so they come from the accessibility tree, which holds
    // each ::before's text as drawn.
    private static async Task<string> PaintedMarkersAsync(IPage page, string selector)
    {
        var cdp = await page.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("DOM.enable");
        await cdp.SendAsync("Accessibility.enable");
        var document = await cdp.SendAsync("DOM.getDocument", new() { ["depth"] = 0 });
        var found = await cdp.SendAsync("DOM.querySelector", new() { ["nodeId"] = document!.Value.GetProperty("root").GetProperty("nodeId").GetInt32(), ["selector"] = selector });
        var described = await cdp.SendAsync("DOM.describeNode", new() { ["nodeId"] = found!.Value.GetProperty("nodeId").GetInt32() });
        var backend = described!.Value.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        var tree = await cdp.SendAsync("Accessibility.getFullAXTree");
        var nodes = new Dictionary<string, System.Text.Json.JsonElement>();
        string? root = null;
        foreach (var node in tree!.Value.GetProperty("nodes").EnumerateArray())
        {
            var id = node.GetProperty("nodeId").GetString()!;
            nodes[id] = node;
            if (node.TryGetProperty("backendDOMNodeId", out var dom) && dom.GetInt32() == backend) root = id;
        }

        string Text(string id)
        {
            var node = nodes[id];
            var text = node.TryGetProperty("role", out var role) && role.GetProperty("value").GetString() == "StaticText" && node.TryGetProperty("name", out var name)
                ? name.GetProperty("value").GetString() ?? "" : "";
            if (text.Length == 0 && node.TryGetProperty("childIds", out var kids))
            {
                foreach (var kid in kids.EnumerateArray()) if (nodes.ContainsKey(kid.GetString()!)) text += Text(kid.GetString()!);
            }

            return text;
        }

        var markers = new List<string>();
        Assert.NotNull(root);
        foreach (var kid in nodes[root!].GetProperty("childIds").EnumerateArray())
        {
            if (!nodes.ContainsKey(kid.GetString()!)) continue;
            var marker = System.Text.RegularExpressions.Regex.Match(Text(kid.GetString()!), @"^(\d+\.)+");
            if (marker.Success) markers.Add(marker.Value);
        }

        await cdp.DetachAsync();
        return string.Join(" ", markers);
    }

    // Gautam 2026-12-13, "a panel which would allow me to style tables ... only when I click in the table": a click in a
    // cell shows the table tools, whose corner button opens Table design; a style tile and an option tick each restyle the
    // table, write the style in the comment line, and keep the menu open; the keys reach the same button from a cell
    // (Alt+F10, up to the column lane, left to the corner) and a tile keeps the focus after Enter.
    // Fails if the corner button is missing or opens no style row, a tile or tick leaves the table or its line unchanged,
    // the menu closes after a choice, or the keys cannot reach it.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Table_design_styles_the_table_from_a_click_in_it_and_from_the_keys()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("Intro\n\n| Task | Owner |\n| --- | --- |\n| Plan | Ana |\n| Review | Ben |");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await editor.GetByText("Ana", new() { Exact = true }).ClickAsync();

        await page.Locator("[data-test=table-menu]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=table-style-header]")).ToHaveAttributeAsync("aria-pressed", "true");
        await page.Locator("[data-test=table-style-grid]").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"^Intro\n\n<!-- table style: grid header-row banded-rows -->\n\| Task"));
        await Assertions.Expect(editor.Locator("[data-test=table]")).ToHaveAttributeAsync("data-tstyle", "grid");
        await page.Locator("[data-test=table-option-total-row]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=table-option-total-row]")).ToHaveAttributeAsync("aria-checked", "true");
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"style: grid header-row banded-rows total-row -->"));
        Assert.Equal("700", await editor.GetByText("Ben", new() { Exact = true }).EvaluateAsync<string>("e => getComputedStyle(e).fontWeight"));
        await page.Keyboard.PressAsync("Escape");

        await editor.GetByText("Ana", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("Alt+F10");
        await page.Keyboard.PressAsync("ArrowUp");
        for (var i = 0; i < 6 && await Active(page) != "table-menu"; i++) await page.Keyboard.PressAsync("ArrowLeft");
        Assert.Equal("table-menu", await Active(page));
        await page.Keyboard.PressAsync("Enter");
        Assert.Equal("table-style-plain", await Active(page));
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"style: plain header-row banded-rows total-row -->"));
        Assert.Equal("table-style-plain", await Active(page));
        Assert.Empty(errors);
    }

    // PR #284 review (thread at TableTools.cs:924): Table design holds tiles, ticks and a number, so it is a dialog named
    // Table design (not a menu of commands), its ticks are checkboxes, its number a named textbox the keys reach, and its
    // opener says whether it is open. Esc goes back to the opener, collapsed.
    // Fails if the panel is a menu, a tick a menuitemcheckbox, the opener has no aria-expanded or stays expanded.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Table_design_is_a_named_dialog_and_Esc_goes_back_to_its_collapsed_opener()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1600, Height = 800 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        await page.Locator("[data-test=play-markdown]").FillAsync("Intro\n\n| Task | Owner |\n| --- | --- |\n| Plan | Ana |");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await editor.GetByText("Ana", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("Alt+F10");
        await page.Keyboard.PressAsync("ArrowUp");
        for (var i = 0; i < 6 && await Active(page) != "table-menu"; i++) await page.Keyboard.PressAsync("ArrowLeft");
        var opener = page.Locator("[data-test=table-menu]");
        await Assertions.Expect(opener).ToHaveAttributeAsync("aria-haspopup", "dialog");
        await Assertions.Expect(opener).ToHaveAttributeAsync("aria-expanded", "false");
        await page.Keyboard.PressAsync("Enter");

        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Table design" });
        await Assertions.Expect(dialog).ToBeVisibleAsync();
        await Assertions.Expect(opener).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Group, new() { Name = "Table style", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(dialog.GetByRole(AriaRole.Button, new() { Name = "Grid", Exact = true })).ToHaveAttributeAsync("aria-pressed", "false");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Checkbox, new() { Name = "Total row" })).ToHaveAttributeAsync("aria-checked", "false");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Checkbox)).ToHaveCountAsync(4);
        await Assertions.Expect(dialog.Locator("[role=menuitem], [role=menuitemcheckbox], [role=menuitemradio]")).ToHaveCountAsync(0);
        var height = dialog.GetByRole(AriaRole.Textbox, new() { Name = "Table height in px" });
        await Assertions.Expect(height).ToBeVisibleAsync();

        await page.Keyboard.PressAsync("End");
        await Assertions.Expect(height).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowUp");
        await page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(height).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(dialog).ToBeHiddenAsync();
        Assert.Equal("table-menu", await Active(page));
        await Assertions.Expect(page.Locator("[data-test=table-menu]")).ToHaveAttributeAsync("aria-expanded", "false");

        // PR #284 round 3 (thread at TableTools.cs:1189): opened by a click, Esc goes back to the opener too, not the text.
        await page.Keyboard.PressAsync("Escape");
        await editor.GetByText("Ana", new() { Exact = true }).ClickAsync();
        await opener.ClickAsync();
        await Assertions.Expect(dialog).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(dialog).ToBeHiddenAsync();
        Assert.Equal("table-menu", await Active(page));
        await Assertions.Expect(opener).ToHaveAttributeAsync("aria-expanded", "false");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(dialog).ToBeVisibleAsync();

        // PR #284 round 4 (thread at TableTools.cs:1193): a second Esc puts the caret back in the cell it was in, as after
        // Alt+F10, not the table picked: a typed letter lands in that cell. Fails if the table is picked.
        await page.Keyboard.PressAsync("Escape");
        Assert.Equal("table-menu", await Active(page));
        await page.Keyboard.PressAsync("Escape");
        Assert.True(await page.EvaluateAsync<bool>(@"() => {
            const s = document.getSelection();
            const cell = document.activeElement.closest('[data-test=cell]');
            return !!cell && s.isCollapsed && cell.contains(s.focusNode) && cell.textContent.includes('Ana'); }"), "the second Esc puts a caret back in the cell");
        await Assertions.Expect(editor.Locator("[data-picked]")).ToHaveCountAsync(0);
        await page.Keyboard.TypeAsync("X");
        await Assertions.Expect(editor.Locator("[data-test=cell]").Filter(new() { HasText = "X" })).ToHaveCountAsync(1);
        var typed = (await editor.Locator("[data-test=cell]").Filter(new() { HasText = "X" }).TextContentAsync())!.Trim();
        Assert.Equal("Ana", typed.Replace("X", ""));
        Assert.Empty(errors);
    }

    // PR #284 review (thread at TableTools.cs:876): in a window shorter than Table design, the panel stays inside the
    // window and scrolls, so its height field is reached by pointer and by keys, also after a choice rebuilds the panel.
    // Fails if the panel runs past the window's bottom, does not scroll, or a focused control lands out of sight.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Table_design_scrolls_to_its_height_field_in_a_short_window()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1280, Height = 200 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("| Task | Owner |\n| --- | --- |\n| Plan | Ana |");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await editor.GetByText("Ana", new() { Exact = true }).ClickAsync();
        await page.Locator("[data-test=table-menu]").ClickAsync();
        var panel = page.Locator("[data-test=table-menu-panel]");
        await Assertions.Expect(panel).ToBeVisibleAsync();

        Task<string> Seen(string test) => page.EvaluateAsync<string>(@"test => {
            const panel = document.querySelector('[data-test=table-menu-panel]').getBoundingClientRect();
            const el = document.querySelector('[data-test=table-menu-panel] [data-test=' + test + ']').getBoundingClientRect();
            const seen = [panel.top >= 0 && panel.bottom <= innerHeight, el.top >= panel.top && el.bottom <= panel.bottom].join(' ');
            return seen == 'true true' ? seen : seen + ' (panel ' + panel.top + '-' + panel.bottom + ', control ' + el.top + '-' + el.bottom + ', window ' + innerHeight + ')'; }", test);
        Assert.True(await panel.EvaluateAsync<bool>("p => p.scrollHeight > p.clientHeight"), "the panel is taller than the window, so it scrolls");

        // By pointer: Fixed is clicked where the panel scrolls it to; the rebuilt panel keeps it in sight and focused.
        await page.Locator("[data-test=table-size-px]").ClickAsync();
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"^<!-- table height: \d+px -->"));
        Assert.Equal("table-size-px", await Active(page));
        Assert.Equal("true true", await Seen("table-size-px"));

        // By keys: Home to the first control, Up round to the height field, a new number.
        await page.Keyboard.PressAsync("Home");
        Assert.Equal("true true", await Seen("table-style-plain"));
        await page.Keyboard.PressAsync("ArrowUp");
        Assert.Equal("table-size-value", await Active(page));
        Assert.Equal("true true", await Seen("table-size-value"));
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("150");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"^<!-- table height: 150px -->"));
        Assert.Equal("table-size-value", await Active(page));
        Assert.Equal("true true", await Seen("table-size-value"));
        Assert.Empty(errors);
    }

    // PR #284 review (threads at awb.css:749 and :750): at 320 CSS px the Multilevel library opened from More fits the
    // window (its tiles shrink, four a row still), so the arrows walk it as a grid and Esc goes back to More. A focused
    // tile shows a ring a checked one does not, and checked text is at least 4.5:1 on its fill in the product's light and
    // dark themes. Fails if a tile or its ring runs past the window, the library scrolls sideways, focus looks like checked,
    // or the checked text is the accent (4.30:1 light, 4.12:1 dark).
    [Fact]
    [Trait("Priority", "P1")]
    public async Task The_multilevel_library_fits_320_px_and_its_focus_is_not_its_check()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 320, Height = 700 } });
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var bar = page.Locator("[data-test=play-toolbar]");
        await page.Locator("[data-test=play-markdown]").FillAsync("1. One\n\n1. Two");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await page.Locator("[data-test=editor-play]").GetByText("One", new() { Exact = true }).ClickAsync();
        await Assertions.Expect(bar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ed-mini"));

        await bar.Locator("[data-test=toolbar-more]").FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        for (var i = 0; i < 40 && await page.EvaluateAsync<string>("() => document.activeElement.dataset.for ?? ''") != "toolbar-multilevel"; i++)
            await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("Enter");
        var tiles = page.Locator("[data-test=toolbar-multilevel-item]");
        await Assertions.Expect(tiles.First).ToBeFocusedAsync();

        Task<string> Fits() => page.EvaluateAsync<string>(@"() => {
            const menu = document.querySelector('[data-test=toolbar-multilevel-menu]');
            const r = menu.getBoundingClientRect();
            const tiles = [...menu.querySelectorAll('[data-test=toolbar-multilevel-item]')];
            return [r.left >= 0 && r.right <= innerWidth, menu.scrollWidth <= menu.clientWidth,
                tiles.every(t => { const q = t.getBoundingClientRect(); return q.left >= 3 && q.right <= innerWidth - 3; }), tiles.length].join(' '); }");
        Assert.Equal("true true true 8", await Fits());

        // The checked tile (1. a. i.) focused, then left: a ring only while focused; an unchecked focused tile has it too.
        Task<string> Ring(int i) => tiles.Nth(i).EvaluateAsync<string>("t => getComputedStyle(t).outlineStyle + ' ' + t.getAttribute('aria-checked')");
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(tiles.Nth(1)).ToBeFocusedAsync();
        Assert.Equal("solid true", await Ring(1));
        await page.Keyboard.PressAsync("ArrowRight");
        Assert.Equal("none true", await Ring(1));
        Assert.Equal("solid false", await Ring(2));
        await page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(tiles.Nth(6)).ToBeFocusedAsync();

        await page.Keyboard.PressAsync("Escape");
        Assert.Equal("toolbar-more", await Active(page));
        Assert.Empty(errors);
    }

    private static Task<string> Active(IPage page) =>
        page.EvaluateAsync<string>("() => document.activeElement.dataset.test ?? ''");

    // Gap left after PR #229: ArrowUp and ArrowDown beside a table were never pressed in Chromium (only Left and Right
    // step over it). From the paragraph above a table, ArrowDown, and from the one below it, ArrowUp, then a letter: the
    // letter lands in the paragraph across the table, and no cell changes. Fails if the arrow walks into a cell, so the
    // letter types there, or the letter is lost.
    [Theory]
    [Trait("Priority", "P1")]
    [InlineData("ArrowDown", "Hello", "World")]
    [InlineData("ArrowUp", "World", "Hello")]
    public async Task ArrowUp_or_ArrowDown_across_a_table_then_a_letter_types_in_no_cell(string key, string from, string to)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("Hello\n\n" + Table + "\n\nWorld\n");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await Assertions.Expect(editor.Locator("[data-test=object][data-type=table]")).ToHaveCountAsync(1);

        await editor.GetByText(from, new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync(key);
        await page.Keyboard.TypeAsync("x");

        // The box follows the editor a task after each change.
        var shown = await box.InputValueAsync();
        for (var tries = 0; !shown.Contains('x', StringComparison.Ordinal) && tries < 50; tries++)
        {
            await page.WaitForTimeoutAsync(100);
            shown = await box.InputValueAsync();
        }

        var blocks = shown.TrimEnd('\n').Split("\n\n");
        Assert.Equal(3, blocks.Length);
        Assert.Equal(Table, blocks[1]);
        Assert.Equal(from, blocks[key == "ArrowDown" ? 0 : 2]);
        // PR #249 review: the exact caret, at the start of the paragraph below or the end of the one above.
        Assert.Equal(key == "ArrowDown" ? "x" + to : to + "x", blocks[key == "ArrowDown" ? 2 : 0]);
        Assert.Empty(errors);
    }

    // PR #249 review (thread at EditorKeyboardE2ETests.cs:43): the arm for a table must leave a plain ArrowUp or
    // ArrowDown to Chromium. Two paragraphs, the caret at the start of one, the arrow, then a letter: it starts the other
    // paragraph. A table after them (round 2, thread at line 86) makes CrossTable look for one: without its check that
    // the caret landed in a cell, it would read a table path from no cell and throw. Fails if the editor moves the caret
    // itself, the letter is lost, or the page throws.
    [Theory]
    [Trait("Priority", "P1")]
    [InlineData("ArrowDown", "Hello", "World")]
    [InlineData("ArrowUp", "World", "Hello")]
    public async Task ArrowUp_or_ArrowDown_between_plain_paragraphs_types_in_the_other(string key, string from, string to)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("Hello\n\nWorld\n\n" + Table + "\n\nEnd\n");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await Assertions.Expect(editor.Locator("[data-test=object][data-type=table]")).ToHaveCountAsync(1);

        await editor.GetByText(from, new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("Home");
        await page.Keyboard.PressAsync(key);
        await page.Keyboard.TypeAsync("x");

        var shown = await box.InputValueAsync();
        for (var tries = 0; !shown.Contains('x', StringComparison.Ordinal) && tries < 50; tries++)
        {
            await page.WaitForTimeoutAsync(100);
            shown = await box.InputValueAsync();
        }

        Assert.Equal((key == "ArrowDown" ? from + "\n\nx" + to : "x" + to + "\n\n" + from) + "\n\n" + Table + "\n\nEnd", shown.TrimEnd('\n'));
        Assert.Empty(errors);
    }

    // Word's Alt+=: on an empty line it makes a Display equation, typed in Word's form and centred, which Markdown writes
    // as a $$ block; in text it makes an inline one; one left empty goes when its popover is left. Fails if Alt+= stays
    // the browser's, the empty-line equation is inline or not centred, the one in text is Display, or an empty one stays.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Alt_equals_makes_a_display_equation_on_an_empty_line_and_an_inline_one_in_text()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("Hello\n\nEnd\n");
        await page.Locator("[data-test=play-load]").ClickAsync();

        await editor.GetByText("Hello", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.PressAsync("Alt+Equal");
        await Assertions.Expect(page.Locator("[data-test=island-math-mode-linear]")).ToHaveAttributeAsync("aria-pressed", "true", new() { Timeout = 10000 });
        await Assertions.Expect(page.Locator("[data-test=island-math-display]")).ToHaveAttributeAsync("aria-pressed", "true");
        await page.Keyboard.TypeAsync("a/b");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(editor.Locator(":scope > p").Nth(1).Locator("[data-test=object][data-display]")).ToHaveCountAsync(1);
        Assert.Equal("center", await editor.Locator(":scope > p").Nth(1).EvaluateAsync<string>("p => getComputedStyle(p).textAlign"));

        await editor.GetByText("End", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.TypeAsync(" ");
        await page.Keyboard.PressAsync("Alt+Equal");
        await Assertions.Expect(page.Locator("[data-test=island-math-display]")).ToHaveAttributeAsync("aria-pressed", "false");
        await page.Keyboard.TypeAsync("x^2");
        await page.Keyboard.PressAsync("Escape");
        await page.Keyboard.PressAsync("Alt+Equal");
        await Assertions.Expect(page.Locator("[data-test=island-source]")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");

        var expected = "Hello\n\n$$\n\\frac{a}{b}\n$$\n\nEnd $x^2$";
        var shown = await box.InputValueAsync();
        for (var tries = 0; shown != expected && tries < 50; tries++)
        {
            await page.WaitForTimeoutAsync(100);
            shown = await box.InputValueAsync();
        }

        Assert.Equal(expected, shown);
        await Assertions.Expect(editor.Locator("[data-test=object]")).ToHaveCountAsync(2);
        Assert.Empty(errors);
    }

    // The equation popover's Templates and Symbols, in Equation mode (Word's linear form): each entry, put in an empty
    // box, stores exactly the LaTeX its button names (data-tex), which LaTeX mode types as it is. A closing bracket reads
    // only after its opener. A template picks its placeholder, so typing replaces it; Esc closes the panel, not the
    // popover. Fails if a template's two forms drift apart (a typo, or a reader change), a symbol stops reading, or the
    // pick or the panel's Esc changes.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Every_equation_template_and_symbol_stores_its_latex_in_equation_mode()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var box = page.Locator("[data-test=play-markdown]");
        await page.Locator("[data-test=play-clear]").ClickAsync();
        await page.Locator("[data-test=editor-play]").ClickAsync();
        await page.Keyboard.PressAsync("Alt+Equal");
        await Assertions.Expect(page.Locator("[data-test=island-math-mode-linear]")).ToHaveAttributeAsync("aria-pressed", "true", new() { Timeout = 10000 });
        var source = page.Locator("[data-test=island-source]");
        var items = page.Locator("[data-test=island-gallery] [data-test=island-gallery-item]");

        // Templates close their panel once one goes in.
        await page.Locator("[data-test=island-templates]").ClickAsync();
        var templates = await items.CountAsync();
        Assert.True(templates > 25, templates + " templates");
        for (var i = 0; i < templates; i++)
        {
            await source.FillAsync("");
            if (await items.CountAsync() == 0) await page.Locator("[data-test=island-templates]").ClickAsync();
            var tex = await items.Nth(i).GetAttributeAsync("data-tex") ?? "";
            await items.Nth(i).ClickAsync();

            // A space after a command word, before a pick (\sin \theta), is no change to the LaTeX: the reader writes none.
            await Assertions.Expect(box).ToHaveValueAsync("$$\n" + System.Text.RegularExpressions.Regex.Replace(tex, @"(\\[A-Za-z]+) (?=\\)", "$1") + "\n$$");
        }

        // Symbols stay open, to put several.
        await page.Locator("[data-test=island-symbols]").ClickAsync();
        var symbols = await items.CountAsync();
        Assert.True(symbols > 90, symbols + " symbols");
        var openers = new Dictionary<string, string> { ["\\rangle"] = "⟨x", ["\\rfloor"] = "⌊x", ["\\rceil"] = "⌈x" };
        var opened = new Dictionary<string, string> { ["\\rangle"] = "\\langle x", ["\\rfloor"] = "\\lfloor x", ["\\rceil"] = "\\lceil x" };
        for (var i = 0; i < symbols; i++)
        {
            var tex = await items.Nth(i).GetAttributeAsync("data-tex") ?? "";
            await source.FillAsync(openers.TryGetValue(tex, out var open) ? open : "");
            await items.Nth(i).ClickAsync();
            await Assertions.Expect(box).ToHaveValueAsync("$$\n" + (opened.TryGetValue(tex, out var before) ? before : "") + tex + "\n$$");
        }

        // A template after text: a space keeps its operands its own, and its placeholder is picked, so typing replaces it.
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("[data-test=island-gallery]")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("[data-test=island-editor]")).ToHaveCountAsync(1);
        await source.FillAsync("2");
        await page.Locator("[data-test=island-templates]").ClickAsync();
        await page.Locator("[data-test=island-gallery-item][data-name=Fraction]").ClickAsync();
        await page.Keyboard.TypeAsync("x+1");
        await Assertions.Expect(source).ToHaveValueAsync("2 (x+1)/(b)");
        await Assertions.Expect(box).ToHaveValueAsync("$$\n2\\frac{x+1}{b}\n$$");
        Assert.Empty(errors);
    }

    // #273 review: Sine in LaTeX mode keeps a space before its pick, so typed x reads \sin x, not the unknown \sinx; and
    // a symbol a key put keeps the focus, so the same key puts it again with no walk back through the grid, and Esc still
    // closes Symbols with the focus back in the box. Fails if the pick glues to the command or the focus jumps to the
    // box after a keyed symbol.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Sine_in_latex_takes_its_argument_and_a_keyed_symbol_can_be_put_again()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var box = page.Locator("[data-test=play-markdown]");
        await page.Locator("[data-test=play-clear]").ClickAsync();
        await page.Locator("[data-test=editor-play]").ClickAsync();
        await page.Keyboard.PressAsync("Alt+Equal");
        await Assertions.Expect(page.Locator("[data-test=island-math-mode-linear]")).ToHaveAttributeAsync("aria-pressed", "true", new() { Timeout = 10000 });
        var source = page.Locator("[data-test=island-source]");

        await page.Locator("[data-test=island-math-mode-latex]").ClickAsync();
        await page.Locator("[data-test=island-templates]").ClickAsync();
        await page.Locator("[data-test=island-gallery-item][data-name=Sine]").ClickAsync();
        await page.Keyboard.TypeAsync("x");
        await Assertions.Expect(source).ToHaveValueAsync("\\sin x");
        await Assertions.Expect(box).ToHaveValueAsync("$$\n\\sin x\n$$");

        await source.FillAsync("");
        await page.Locator("[data-test=island-math-mode-linear]").ClickAsync();
        await page.Locator("[data-test=island-symbols]").ClickAsync();
        var last = page.Locator("[data-test=island-gallery] [data-test=island-gallery-item]").Last;
        await last.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(last).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(source).ToHaveValueAsync("ℵℵ");
        // PR #284 review: a mouse click on the tile the key left focused is a press, so the focus goes back to the box.
        await last.ClickAsync();
        await Assertions.Expect(source).ToHaveValueAsync("ℵℵℵ");
        await Assertions.Expect(source).ToBeFocusedAsync();
        await last.FocusAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("[data-test=island-gallery]")).ToHaveCountAsync(0);
        await Assertions.Expect(source).ToBeFocusedAsync();
        Assert.Empty(errors);
    }

    // A SMILES's Templates: a molecule replaces the source, a group goes in at the caret. Fails if a molecule is put
    // beside what was there, or a group replaces it.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task Smiles_templates_replace_with_a_molecule_and_insert_a_group_at_the_caret()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync("```smiles\nCC\n```\n");
        await page.Locator("[data-test=play-load]").ClickAsync();
        await page.Locator("[data-test=editor-play] [data-test=object][data-type=smiles]").ClickAsync();
        var source = page.Locator("[data-test=island-source]");
        await Assertions.Expect(source).ToHaveValueAsync("CC");

        await page.Locator("[data-test=island-templates]").ClickAsync();
        await page.Locator("[data-test=island-gallery-item][data-name=Benzene]").ClickAsync();
        await Assertions.Expect(source).ToHaveValueAsync("c1ccccc1");
        await page.Keyboard.PressAsync("Home");
        await page.Locator("[data-test=island-templates]").ClickAsync();
        await page.Locator("[data-test=island-gallery-item][data-name=Methyl]").ClickAsync();
        await Assertions.Expect(source).ToHaveValueAsync("Cc1ccccc1");
        await Assertions.Expect(box).ToHaveValueAsync("```smiles\nCc1ccccc1\n```");
        Assert.Empty(errors);
    }

    private async Task ArrowPastThenTypeAsync(string markdown, string type, string expected)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl + "/editor-playground.html");
        var editor = page.Locator("[data-test=editor-play]");
        var box = page.Locator("[data-test=play-markdown]");
        await box.FillAsync(markdown);
        await page.Locator("[data-test=play-load]").ClickAsync();
        await Assertions.Expect(editor.Locator("[data-test=object][data-type=" + type + "]")).ToHaveCountAsync(1);

        await editor.GetByText("Hello", new() { Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.TypeAsync("x");

        // The box follows the editor a task after each change.
        var shown = await box.InputValueAsync();
        for (var tries = 0; shown != expected && tries < 50; tries++)
        {
            await page.WaitForTimeoutAsync(100);
            shown = await box.InputValueAsync();
        }

        Assert.Equal(expected, shown);
        await Assertions.Expect(editor.Locator(":scope > p")).ToHaveCountAsync(3);
        await Assertions.Expect(editor.Locator(":scope > p").Nth(2)).ToHaveTextAsync("x");
        await Assertions.Expect(editor.Locator(":scope > p").Nth(1).Locator("[data-test=object][data-type=" + type + "]")).ToHaveCountAsync(1);
        Assert.Empty(errors);
    }
}
