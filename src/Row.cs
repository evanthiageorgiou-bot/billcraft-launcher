using System;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;

namespace BillCraft
{
    /// What a line, card or tile shows. Buttons in it are told apart by number.
    class Row : INotifyPropertyChanged
    {
        static readonly string[] Tints = { "#5C6BC0", "#00897B", "#C2185B", "#EF6C00", "#6D4C41", "#7B1FA2", "#2E7D32", "#1976D2", "#AD8A00", "#546E7A" };

        public event PropertyChangedEventHandler PropertyChanged;
        ImageSource icon, banner;
        bool firstOn = true, chosen;
        string first;

        public string Title { get; set; }
        public string Text { get; set; }
        public string Detail { get; set; }
        public string Badge { get; set; }
        public string Second { get; set; }
        public string Third { get; set; }
        public string Fourth { get; set; }
        public bool On { get; set; }
        public bool CanSwitch { get; set; }
        public object Item; // what it stands for

        public string First { get { return first; } set { first = value; Changed("First"); Changed("FirstName"); } }
        public bool FirstOn { get { return firstOn; } set { firstOn = value; Changed("FirstOn"); } }
        public bool Chosen { get { return chosen; } set { chosen = value; Changed("Chosen"); } }
        public ImageSource Icon { get { return icon; } set { icon = value; Changed("Icon"); Changed("HasIcon"); } }
        public ImageSource Banner { get { return banner; } set { banner = value; Changed("Banner"); Changed("HasBanner"); } }
        public bool HasBanner { get { return banner != null; } }
        public bool HasIcon { get { return icon != null; } }

        public string FirstName { get { return First + " " + Title; } }
        public string SecondName { get { return Second + " " + Title; } }
        public string ThirdName { get { return Third + " " + Title; } }
        public string FourthName { get { return Fourth + " " + Title; } }
        public string RemoveName { get { return "Remove " + Title; } }

        public string Initials
        {
            get
            {
                var words = (Title ?? "").Split(' ', '-', '_').Where(w => w.Length > 0 && char.IsLetterOrDigit(w[0])).Take(2);
                return string.Concat(words.Select(w => char.ToUpper(w[0])));
            }
        }

        public Brush Tint
        {
            get
            {
                var sum = (Title ?? "").Aggregate(7, (n, c) => (n * 31 + c) & 0xFFFFFF);
                return (Brush)new BrushConverter().ConvertFromString(Tints[sum % Tints.Length]);
            }
        }

        void Changed(string name) { var p = PropertyChanged; if (p != null) p(this, new PropertyChangedEventArgs(name)); }
    }
}
