using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JsonTreeViewer.Models;

/// <summary>Excel-style validation rule applied to a form field.</summary>
public enum FormValidationType
{
    /// <summary>Any value is accepted (default).</summary>
    Any,

    /// <summary>Value must be an integer, optionally within a range.</summary>
    WholeNumber,

    /// <summary>Value must be a number, optionally within a range.</summary>
    Decimal,

    /// <summary>Value must be one of a comma-separated list.</summary>
    List,

    /// <summary>Text length must be within an optional range.</summary>
    TextLength
}

/// <summary>
/// A per-field validation rule. Bounds and list entries are edited as free text;
/// blank bounds are treated as "no limit". A rule never blocks an empty value or
/// JSON null - only the value itself is checked.
/// </summary>
public sealed partial class FormValidation : ObservableObject
{
    [ObservableProperty]
    private FormValidationType _type = FormValidationType.Any;

    /// <summary>Lower bound (numeric value or text length). Blank means no minimum.</summary>
    [ObservableProperty]
    private string _min = string.Empty;

    /// <summary>Upper bound (numeric value or text length). Blank means no maximum.</summary>
    [ObservableProperty]
    private string _max = string.Empty;

    /// <summary>Comma- or newline-separated allowed values (for <see cref="FormValidationType.List"/>).</summary>
    [ObservableProperty]
    private string _listItems = string.Empty;

    /// <summary>All selectable validation types (for the type drop-down).</summary>
    public static FormValidationType[] AllTypes { get; } = Enum.GetValues<FormValidationType>();

    /// <summary>True when the rule uses min/max bounds.</summary>
    public bool ShowBounds => Type is FormValidationType.WholeNumber or FormValidationType.Decimal or FormValidationType.TextLength;

    /// <summary>True when the rule uses an allowed-values list.</summary>
    public bool ShowList => Type == FormValidationType.List;

    /// <summary>Hint describing the current rule's bounds.</summary>
    public string BoundsHint => Type switch
    {
        FormValidationType.WholeNumber => "Integer range",
        FormValidationType.Decimal => "Numeric range",
        FormValidationType.TextLength => "Text length",
        _ => string.Empty
    };

    partial void OnTypeChanged(FormValidationType value)
    {
        OnPropertyChanged(nameof(ShowBounds));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(BoundsHint));
    }

    /// <summary>Validates <paramref name="value"/>; returns false with a message in <paramref name="error"/>.</summary>
    public bool Validate(string? value, out string error)
    {
        error = string.Empty;

        if (Type == FormValidationType.Any || value is null)
        {
            return true;
        }

        switch (Type)
        {
            case FormValidationType.WholeNumber:
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
                {
                    error = "Must be a whole number.";
                    return false;
                }

                return CheckRange(whole, out error);

            case FormValidationType.Decimal:
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var dec))
                {
                    error = "Must be a number.";
                    return false;
                }

                return CheckRange(dec, out error);

            case FormValidationType.TextLength:
                return CheckRange(value.Length, out error, "Length");

            case FormValidationType.List:
                var allowed = AllowedValues();
                if (allowed.Count > 0 && !allowed.Contains(value))
                {
                    error = "Must be one of: " + string.Join(", ", allowed);
                    return false;
                }

                return true;

            default:
                return true;
        }
    }

    /// <summary>Copies another rule's settings into this instance.</summary>
    public void CopyFrom(FormValidation other)
    {
        Type = other.Type;
        Min = other.Min;
        Max = other.Max;
        ListItems = other.ListItems;
    }

    private bool CheckRange(double value, out string error, string label = "Value")
    {
        error = string.Empty;

        if (double.TryParse(Min, NumberStyles.Float, CultureInfo.InvariantCulture, out var min) && value < min)
        {
            error = $"{label} must be at least {Min.Trim()}.";
            return false;
        }

        if (double.TryParse(Max, NumberStyles.Float, CultureInfo.InvariantCulture, out var max) && value > max)
        {
            error = $"{label} must be at most {Max.Trim()}.";
            return false;
        }

        return true;
    }

    /// <summary>The parsed allowed values (for the value drop-down).</summary>
    public IReadOnlyList<string> AllowedValues()
    {
        var result = new List<string>();
        foreach (var part in ListItems.Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    partial void OnListItemsChanged(string value) => AllowedValuesChanged?.Invoke();

    /// <summary>Raised when the parsed allowed values may have changed.</summary>
    public event System.Action? AllowedValuesChanged;
}
