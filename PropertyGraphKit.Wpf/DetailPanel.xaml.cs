using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using PropertyGraphKit.Core.Inheritance;

namespace PropertyGraphKit.Wpf;

/// <summary>実効値と上書き状態を表示し、スカラーとリストの構造を編集する詳細パネル。</summary>
public partial class DetailPanel : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(InheritableObject), typeof(DetailPanel),
        new PropertyMetadata(null, static (target, _) => ((DetailPanel)target).RefreshInspection()));

    private PropertyInspection? _inspection;

    public DetailPanel()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshInspection();
        Unloaded += (_, _) => DetachInspection();
    }

    /// <summary>表示と編集の対象。モデルの破棄は呼び出し側が行う。</summary>
    public InheritableObject? Model
    {
        get => (InheritableObject?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private void RefreshInspection()
    {
        DetachInspection();
        if (IsLoaded && Model is { } model)
        {
            _inspection = new PropertyInspection(model);
            PropertyRows.ItemsSource = _inspection.Rows;
            CollectionRows.ItemsSource = _inspection.Lists;
        }
    }

    private void DetachInspection()
    {
        if (_inspection is null)
            return;

        _inspection.Dispose();
        _inspection = null;
        PropertyRows.ItemsSource = null;
        CollectionRows.ItemsSource = null;
    }

    private void ListAdd_Click(object sender, RoutedEventArgs e)
    {
        var picker = PickerFor(sender);
        if (picker.DataContext is not InspectedList list)
            return;
        list.Add();
        picker.SelectedIndex = list.Items.Count - 1;
    }

    private void ListRemove_Click(object sender, RoutedEventArgs e)
    {
        var picker = PickerFor(sender);
        if (picker.DataContext is not InspectedList list || picker.SelectedItem is not InspectedListItem item)
            return;
        list.Remove(item.Id);
        picker.SelectedIndex = Math.Min(item.Index, list.Items.Count - 1);
    }

    private void ListMoveUp_Click(object sender, RoutedEventArgs e) => MoveListItem(PickerFor(sender), -1);
    private void ListMoveDown_Click(object sender, RoutedEventArgs e) => MoveListItem(PickerFor(sender), 1);

    private static void MoveListItem(ComboBox picker, int offset)
    {
        if (picker.DataContext is not InspectedList list || picker.SelectedItem is not InspectedListItem item)
            return;
        var index = item.Index + offset;
        if (index < 0 || index >= list.Items.Count)
            return;
        list.Move(item.Id, index);
        picker.SelectedValue = item.Id;
    }

    private void ListClear_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is InspectedList list)
            list.ClearStructureOverride();
    }

    private static ComboBox PickerFor(object sender) => (ComboBox)((Button)sender).CommandParameter;

    private void ValueInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox input)
        {
            Apply(input);
            e.Handled = true;
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => Apply(InputFor(sender));

    private void SetNull_Click(object sender, RoutedEventArgs e)
    {
        var input = InputFor(sender);
        if (input.DataContext is InspectedProperty row && ScalarTextConverter.AcceptsNull(row.Schema.Type))
        {
            row.SetValue(null);
            RefreshInput(input);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        var input = InputFor(sender);
        if (input.DataContext is InspectedProperty row)
        {
            row.ClearOverride();
            RefreshInput(input);
        }
    }

    private static TextBox InputFor(object sender) => (TextBox)((Button)sender).CommandParameter;

    private static void Apply(TextBox input)
    {
        if (input.DataContext is not InspectedProperty row)
            return;

        object? value;
        try
        {
            value = ScalarTextConverter.Parse(input.Text, row.Schema.Type, input.Language.GetSpecificCulture());
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException or NotSupportedException)
        {
            var binding = input.GetBindingExpression(TextBox.TextProperty);
            if (binding is not null)
            {
                var type = Nullable.GetUnderlyingType(row.Schema.Type) ?? row.Schema.Type;
                Validation.MarkInvalid(binding, new ValidationError(new ExceptionValidationRule(), binding,
                    $"{type.Name} 型の値を入力してください。", error));
            }
            return;
        }

        row.SetValue(value);
        RefreshInput(input);
    }

    private static void RefreshInput(TextBox input)
    {
        if (input.GetBindingExpression(TextBox.TextProperty) is { } binding)
        {
            Validation.ClearInvalid(binding);
            binding.UpdateTarget();
        }
    }
}

internal sealed class ScalarTextConverter : IValueConverter
{
    internal static bool AcceptsNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    internal static object? Parse(string text, Type type, CultureInfo culture)
    {
        var scalarType = Nullable.GetUnderlyingType(type) ?? type;
        if (scalarType == typeof(string))
            return text;

        if (AcceptsNull(type) && string.IsNullOrWhiteSpace(text))
            return null;

        if (scalarType == typeof(DateTime))
            return DateTime.Parse(text, culture, DateTimeStyles.RoundtripKind);

        if (scalarType == typeof(nint))
            return nint.Parse(text, culture);

        if (scalarType == typeof(nuint))
            return nuint.Parse(text, culture);

        return TypeDescriptor.GetConverter(scalarType).ConvertFromString(null, culture, text);
    }

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.ToString("O", culture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", culture),
            IFormattable formattable => formattable.ToString(null, culture),
            _ => value.ToString() ?? string.Empty
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

internal sealed class NullableScalarVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
        => value is Type type && ScalarTextConverter.AcceptsNull(type) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
