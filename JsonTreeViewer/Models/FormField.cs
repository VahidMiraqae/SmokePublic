using System;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JsonTreeViewer.Models;

/// <summary>
/// A single editable leaf shown in the form view. Boolean leaves get a checkbox;
/// every field has a null checkbox and can be switched to a plain text box.
/// Committed values are raised through <see cref="ValueCommitted"/> so the view
/// model can save the file.
/// </summary>
public sealed partial class FormField : ObservableObject
{
    private readonly DispatcherTimer _debounce;

    /// <summary>True while properties are being set programmatically (suppresses debounce).</summary>
    private bool _updating;

    /// <summary>True while the boolean checkbox is being set programmatically (suppresses commit).</summary>
    private bool _suppressBoolCommit;

    public FormField(string path, string name, string typeLabel, string value)
    {
        Path = path;
        Name = name;
        _displayName = name;
        TypeLabel = typeLabel;
        _editValue = value;
        _boolValue = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        _isNull = typeLabel == "null";

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _debounce.Tick += OnDebounceTick;

        // Keep the List value drop-down in sync with the rule, and refresh the
        // kebab indicator dot when the rule type changes.
        Validation.PropertyChanged += (_, _) =>
        {
            RefreshAllowedValues();
            OnPropertyChanged(nameof(HasValidationRule));
        };
        Validation.AllowedValuesChanged += RefreshAllowedValues;
    }

    /// <summary>The allowed values shown when the rule is a List.</summary>
    public System.Collections.ObjectModel.ObservableCollection<string> AllowedValues { get; } = new();

    /// <summary>The value picked from the List drop-down.</summary>
    [ObservableProperty]
    private string? _selectedListValue;

    /// <summary>True when the value editor is a drop-down of allowed values.
    /// The List rule takes precedence over the boolean checkbox.</summary>
    public bool ShowValueComboBox => Validation.ShowList && !IsTextMode;

    private void RefreshAllowedValues()
    {
        AllowedValues.Clear();
        foreach (var item in Validation.AllowedValues())
        {
            AllowedValues.Add(item);
        }

        _updating = true;
        SelectedListValue = AllowedValues.Contains(EditValue) ? EditValue : null;
        _updating = false;

        OnPropertyChanged(nameof(ShowValueComboBox));
        OnPropertyChanged(nameof(ShowCheckBox));
        OnPropertyChanged(nameof(ShowTextBox));
    }

    partial void OnSelectedListValueChanged(string? value)
    {
        if (_updating || value is null)
        {
            return;
        }

        // Picking from the list saves immediately (after validation).
        _debounce.Stop();
        EditValue = value;
        CommitValue(value);
    }

    /// <summary>JSON path of the leaf, e.g. $.items[0].name.</summary>
    public string Path { get; }

    /// <summary>Display name (property name or array index).</summary>
    public string Name { get; }

    /// <summary>User-friendly label for this field; editable and persisted.</summary>
    [ObservableProperty]
    private string _displayName;

    /// <summary>True while the friendly name is being edited (double-clicked).</summary>
    [ObservableProperty]
    private bool _isNameEditing;

    /// <summary>Value type: string, number, boolean or null.</summary>
    public string TypeLabel { get; }

    /// <summary>True for boolean leaves, which get a checkbox in dedicated mode.</summary>
    public bool IsBoolean => TypeLabel == "boolean";

    /// <summary>Raised with the new value when the user commits an edit.</summary>
    public event Action<FormField, string>? ValueCommitted;

    /// <summary>True when the field is shown as a plain text box.</summary>
    [ObservableProperty]
    private bool _isTextMode;

    /// <summary>Text shown in the plain text box (also the source for the checkbox).</summary>
    [ObservableProperty]
    private string _editValue;

    /// <summary>Checkbox state for boolean leaves.</summary>
    [ObservableProperty]
    private bool _boolValue;

    /// <summary>True when the leaf's value is JSON null.</summary>
    [ObservableProperty]
    private bool _isNull;

    /// <summary>The Excel-style validation rule for this field.</summary>
    public FormValidation Validation { get; } = new();

    /// <summary>True when the validation editor is expanded.</summary>
    [ObservableProperty]
    private bool _isValidationOpen;

    /// <summary>All selectable validation types (for the type drop-down).</summary>
    public FormValidationType[] ValidationTypes => FormValidation.AllTypes;

    /// <summary>Message shown when the current value fails validation.</summary>
    [ObservableProperty]
    private string _validationError = string.Empty;

    /// <summary>True when a validation error is currently shown.</summary>
    public bool HasValidationError => ValidationError.Length > 0;

    /// <summary>Informational message (e.g. editor value differs from the file).</summary>
    [ObservableProperty]
    private string _noticeMessage = string.Empty;

    /// <summary>True when an informational notice is currently shown.</summary>
    public bool HasNotice => NoticeMessage.Length > 0;

    /// <summary>True when a non-default validation rule is set (drives the kebab dot).</summary>
    public bool HasValidationRule => Validation.Type != FormValidationType.Any;

    /// <summary>True when the dedicated boolean checkbox is shown (unless a List rule is active).</summary>
    public bool ShowCheckBox => IsBoolean && !IsTextMode && !ShowValueComboBox;

    /// <summary>
    /// True only for boolean leaves. String/number/null leaves are already shown
    /// as a text box, so the dedicated-element/text toggle adds nothing for them.
    /// </summary>
    public bool ShowTextToggle => IsBoolean;

    /// <summary>True when the plain text box is shown (not the checkbox or the list drop-down).</summary>
    public bool ShowTextBox => !ShowCheckBox && !ShowValueComboBox;

    /// <summary>False only when the null box is checked in dedicated mode (value editor disabled).</summary>
    public bool CanEditValue => IsTextMode || !IsNull;

    partial void OnIsTextModeChanged(bool value)
    {
        if (value)
        {
            // Entering text mode: cancel any pending debounce.
            _debounce.Stop();
        }
        else
        {
            // Leaving text mode: flush any pending edit, then resync derived state.
            FlushPending();

            _updating = true;
            _suppressBoolCommit = true;
            IsNull = string.Equals(EditValue, "null", StringComparison.Ordinal);
            BoolValue = string.Equals(EditValue, "true", StringComparison.OrdinalIgnoreCase);
            _suppressBoolCommit = false;
            _updating = false;
        }

        OnPropertyChanged(nameof(ShowCheckBox));
        OnPropertyChanged(nameof(ShowTextBox));
        OnPropertyChanged(nameof(CanEditValue));
    }

    partial void OnValidationErrorChanged(string value) => OnPropertyChanged(nameof(HasValidationError));

    partial void OnNoticeMessageChanged(string value) => OnPropertyChanged(nameof(HasNotice));

    partial void OnIsNullChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEditValue));

        if (_updating)
        {
            return;
        }

        if (value)
        {
            // Checking null saves immediately (null always satisfies validation).
            _debounce.Stop();
            ValidationError = string.Empty;
            NoticeMessage = string.Empty;
            ValueCommitted?.Invoke(this, "null");
        }
        else
        {
            // Restoring a value: clear the stale "null" text so the user starts
            // fresh, without saving anything yet. The file still holds null until
            // the user enters a value, so flag the mismatch.
            _debounce.Stop();
            _updating = true;
            _suppressBoolCommit = true;
            BoolValue = false;
            EditValue = string.Empty;
            _suppressBoolCommit = false;
            _updating = false;

            NoticeMessage = IsTextMode
                ? string.Empty
                : "Value is still null in the file. Enter a value to replace it.";
        }
    }

    partial void OnBoolValueChanged(bool value)
    {
        // Keep the text in sync without triggering the debounce.
        _updating = true;
        EditValue = value ? "true" : "false";
        _updating = false;

        if (_suppressBoolCommit)
        {
            return;
        }

        // A checkbox toggle saves immediately (after validation).
        _debounce.Stop();
        CommitValue(EditValue);
    }

    partial void OnEditValueChanged(string value)
    {
        if (_updating)
        {
            return;
        }

        // Debounce: save one second after the user stops typing.
        _debounce.Stop();
        _debounce.Start();
    }

    private void FlushPending()
    {
        if (_debounce.IsEnabled)
        {
            _debounce.Stop();
            CommitValue(EditValue);
        }
    }

    private void OnDebounceTick(object? sender, EventArgs e)
    {
        _debounce.Stop();
        CommitValue(EditValue);
    }

    /// <summary>
    /// Validates then commits a value. An invalid value sets the error message and
    /// is NOT saved; a valid value clears the message and saves.
    /// </summary>
    private void CommitValue(string value)
    {
        if (!Validation.Validate(value, out var error))
        {
            ValidationError = error;
            return;
        }

        ValidationError = string.Empty;
        NoticeMessage = string.Empty;
        ValueCommitted?.Invoke(this, value);
    }

    /// <summary>Re-runs validation on the current value (e.g. after editing the rule).</summary>
    public void Revalidate()
    {
        ValidationError = Validation.Validate(EditValue, out var error) ? string.Empty : error;
    }
}
