// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The base JSON writes popup and widget ids as plain numbers and reads them from numbers only.</summary>
public sealed class IdNumberJsonTests
{
    [Test]
    public async Task APopupIdIsWrittenAsItsNumber() =>
        await Assert.That(JsonSerializer.Serialize(new PopupId(7), BaseJson.Options)).IsEqualTo("7");

    [Test]
    public async Task AWidgetIdIsWrittenAsItsNumber() =>
        await Assert.That(JsonSerializer.Serialize(new WidgetId(long.MaxValue), BaseJson.Options)).IsEqualTo("9223372036854775807");

    [Test]
    public async Task AnOpenPopupListsItsIdAsANumber()
    {
        string json = JsonSerializer.Serialize(new OpenPopup(new PopupId(3), "sample.rename", "{}", null, "counter"), BaseJson.Options);

        using JsonDocument document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("id").ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(document.RootElement.GetProperty("id").GetInt64()).IsEqualTo(3L);
    }

    [Test]
    public async Task ADashboardColumnListsItsWidgetAsANumber()
    {
        string json = JsonSerializer.Serialize(new DashboardColumn(new WidgetId(2), "sample.counter", 1.0, WidgetPlacement.Docked, "{}",
            null),
            BaseJson.Options);

        using JsonDocument document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("widget").GetInt64()).IsEqualTo(2L);
    }

    [Test]
    public async Task IdsAreReadFromNumbers()
    {
        PopupId popup = JsonSerializer.Deserialize<PopupId>("12", BaseJson.Options);
        WidgetId widget = JsonSerializer.Deserialize<WidgetId>("0", BaseJson.Options);

        await Assert.That(popup).IsEqualTo(new PopupId(12));
        await Assert.That(widget).IsEqualTo(new WidgetId(0));
    }

    [Test]
    [Arguments("{\"value\":7}")]
    [Arguments("\"7\"")]
    [Arguments("7.5")]
    [Arguments("9223372036854775808")]
    [Arguments("null")]
    public async Task AnythingButAWholeNumberIsRefused(string json)
    {
        JsonException? refused = null;
        try
        {
            _ = JsonSerializer.Deserialize<PopupId>(json, BaseJson.Options);
        }
        catch (JsonException exception)
        {
            refused = exception;
        }

        await Assert.That(refused).IsNotNull();
        await Assert.That(refused!.Message).StartsWith("A PopupId is a whole number."); // Asserted not null above.
    }
}
