using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace BillCraft;

/// What a line, card or tile shows. Buttons in it are told apart by number.
public class Row : INotifyPropertyChanged
{
    static readonly IBrush[] Tints = new[] { "#5C6BC0", "#00897B", "#C2185B", "#EF6C00", "#6D4C41", "#7B1FA2", "#2E7D32", "#1976D2", "#AD8A00", "#546E7A" }.Select(c => (IBrush)Brush.Parse(c).ToImmutable()).ToArray();

    public event PropertyChangedEventHandler PropertyChanged;
    Bitmap icon, banner;
    bool firstOn = true, chosen;
    string first;

    public string Title { get; init; }
    public string Text { get; init; }
    public string Detail { get; init; }
    public string Badge { get; init; }
    public string Second { get; init; }
    public string Third { get; init; }
    public string Fourth { get; init; }
    public bool On { get; init; }
    public bool CanSwitch { get; init; }
    public object Item { get; init; } // what it stands for

    public string First { get => first; set { first = value; Changed(); Changed(nameof(FirstName)); } }
    public bool FirstOn { get => firstOn; set { firstOn = value; Changed(); } }
    public bool Chosen { get => chosen; set { chosen = value; Changed(); } }
    public Bitmap Icon { get => icon; set { icon = value; Changed(); Changed(nameof(HasIcon)); } }
    public Bitmap Banner { get => banner; set { banner = value; Changed(); Changed(nameof(HasBanner)); } }
    public bool HasIcon => icon != null;
    public bool HasBanner => banner != null;
    public bool HasText => Text != null;

    public string FirstName => First + " " + Title;
    public string SecondName => Second + " " + Title;
    public string ThirdName => Third + " " + Title;
    public string FourthName => Fourth + " " + Title;
    public string RemoveName => "Remove " + Title;

    public string Initials => string.Concat((Title ?? "").Split(' ', '-', '_').Where(w => w.Length > 0 && char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpper(w[0])));
    public IBrush Tint => Tints[(Title ?? "").Aggregate(7, (n, c) => (n * 31 + c) & 0xFFFFFF) % Tints.Length];

    void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
