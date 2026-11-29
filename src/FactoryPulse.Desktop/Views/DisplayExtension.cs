using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace FactoryPulse.Desktop.Views;

public sealed class DisplayExtension : MarkupExtension
{
    public string Path { get; set; } = ".";
    public string Kind { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var relative = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1);
        var binding = new MultiBinding { Mode = BindingMode.OneWay, Converter = new DisplayConverter(Kind) };
        binding.Bindings.Add(new Binding(Path));
        binding.Bindings.Add(new Binding("DataContext.Labels.Language") { RelativeSource = relative });
        if (Kind == "Machine")
        {
            binding.Bindings.Add(new Binding("DataContext.Fleet.MachineCodes") { RelativeSource = relative });
        }

        return binding.ProvideValue(serviceProvider);
    }

    private sealed class DisplayConverter(string kind) : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            bool german = Equals(values[1], "de");
            CultureInfo format = CultureInfo.GetCultureInfo(german ? "de-DE" : "en-US");
            object value = values[0];
            if (value is null || value == DependencyProperty.UnsetValue)
            {
                return Services.Localization.Translate(kind switch
                {
                    "AllSeverities" => "AllSeverities",
                    "AllMachines" => "AllMachines",
                    "User" => "SignedOut",
                    _ => "None"
                }, german);
            }

            return value switch
            {
                DateTimeOffset time => time.ToLocalTime().ToString("g", format),
                double number => number.ToString(kind == "Percent" ? "P0" : "N1", format),
                int number => number.ToString("N0", format),
                long number => number.ToString("N0", format),
                Guid id when values.Length == 3 && values[2] is IReadOnlyDictionary<Guid, string> codes &&
                    codes.TryGetValue(id, out string? code) => code,
                Guid id => id.ToString("D"),
                Enum symbol => Services.Localization.Translate(symbol.ToString(), german),
                string text when kind is not ("Text" or "User" or "AllMachines") => Services.Localization.Translate(text, german),
                _ => value
            };
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
