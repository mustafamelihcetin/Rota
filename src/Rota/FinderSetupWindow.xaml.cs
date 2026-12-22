using System.Windows;
using System.Windows.Controls;
using Rota.Discover;

namespace Rota;

/// <summary>
/// First-run setup (and later "Bölge ve meslek…"): province + district from the map, then the kind of work.
/// Only what the user ticks is searched for.
/// </summary>
public partial class FinderSetupWindow : Window
{
    private static AvData D => Finder.Data;
    private List<District> _districts = [];
    private CancellationTokenSource? _load;
    private readonly bool _firstRun;

    public FinderSetupWindow(bool firstRun)
    {
        InitializeComponent();
        _firstRun = firstRun;
        if (firstRun) Cancel.Content = "Çık";
        foreach (var (name, _) in Regions.Provinces) Province.Items.Add(name);
        BuildFields();
        if (!firstRun) Province.SelectedItem = D.Settings.Province;
    }

    // ---------- where ----------

    private async void OnProvince(object sender, SelectionChangedEventArgs e) => await LoadDistricts();
    private async void OnRetry(object sender, RoutedEventArgs e) => await LoadDistricts();

    private async Task LoadDistricts()
    {
        if (Province.SelectedItem is not string province) return;
        _load?.Cancel();
        _load = new CancellationTokenSource();
        var ct = _load.Token;
        District.IsEnabled = false; Retry.Visibility = Visibility.Collapsed; Start.IsEnabled = false;
        DistrictStatus.Text = "İlçeler haritadan alınıyor… Harita sunucusu yoğunsa bir dakika kadar sürebilir; bu il bir daha beklemez.";
        var list = await Regions.DistrictsAsync(province, ct);
        if (ct.IsCancellationRequested) return;
        _districts = list;
        District.Items.Clear();
        if (list.Count == 0)
        {
            Retry.Visibility = Visibility.Visible;
            // Editing the same province offline: the saved place still holds, only the fields can change.
            if (D.Settings.SetupDone && D.Settings.Province == province)
            {
                District.Items.Add(D.Settings.HomeName.Length > 0 ? D.Settings.HomeName : province);
                District.SelectedIndex = 0;
                Start.IsEnabled = true;
                DistrictStatus.Text = "İlçe listesi şu an alınamadı; kayıtlı yerin aynen kalır.";
            }
            else DistrictStatus.Text = "İlçe listesi alınamadı. İnternet bağlantını kontrol edip tekrar dene.";
            return;
        }
        District.Items.Add($"Tüm {province}");
        foreach (var d in list.Where(d => d.Name != province).OrderBy(d => d.Name, StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), true)))
            District.Items.Add(d.Name);
        District.SelectedIndex = !_firstRun && D.Settings.Province == province && District.Items.Contains(D.Settings.HomeName) ? District.Items.IndexOf(D.Settings.HomeName) : 0;
        District.IsEnabled = true; Start.IsEnabled = true;
        DistrictStatus.Text = $"{list.Count - 1} ilçe bulundu. Bir ilçe seçersen çevresindeki 45 km taranır, “Tüm {province}” ile bütün il.";
    }

    // ---------- what ----------

    private readonly Dictionary<string, CheckBox> _fieldBoxes = [];
    private readonly List<(FieldPreset Field, CheckBox Box)> _jobBoxes = [];

    private void BuildFields()
    {
        var s = D.Settings;
        var ticked = new HashSet<string>(s.Wanted, StringComparer.CurrentCultureIgnoreCase);
        foreach (var p in Presets.All)
        {
            // Later edits: a field is on when the saved setup used it.
            var on = !_firstRun && (p.Id == "bt" ? s.IsIt || p.Groups.SelectMany(g => g.Jobs).Any(ticked.Contains) : p.Groups.SelectMany(g => g.Jobs).Any(ticked.Contains));
            var cb = new CheckBox { Content = p.Title, IsChecked = on, Tag = p, Style = (Style)FindResource("ChoiceChip") };
            cb.Checked += (_, _) => ShowGroups(); cb.Unchecked += (_, _) => ShowGroups();
            _fieldBoxes[p.Id] = cb;
            Fields.Children.Add(cb);
        }
        ShowGroups();
        if (!_firstRun && !s.IsIt)
        {
            foreach (var (_, box) in _jobBoxes) box.IsChecked = ticked.Contains((string)box.Content);
            var listed = Presets.All.SelectMany(p => p.Groups).SelectMany(g => g.Jobs).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            CustomJobs.Text = string.Join(", ", s.Wanted.Where(w => !listed.Contains(w)));
        }
        else if (!_firstRun) CustomJobs.Text = string.Join(", ", s.ExtraKeywords);
    }

    /// <summary>Under each chosen field, its suggested jobs; ticks survive switching fields on and off.</summary>
    private void ShowGroups()
    {
        var keep = _jobBoxes.ToDictionary(x => x.Field.Id + "|" + x.Box.Content, x => x.Box.IsChecked == true);
        Groups.Children.Clear(); _jobBoxes.Clear();
        foreach (var p in Presets.All.Where(p => _fieldBoxes.TryGetValue(p.Id, out var b) && b.IsChecked == true))
        {
            // Each chosen field gets a quiet card: its name, then its job groups as chips.
            var card = new StackPanel();
            var border = new Border { Child = card, Padding = new Thickness(18, 14, 18, 8), Margin = new Thickness(0, 0, 0, 10), Style = (Style)FindResource("Card") };
            Groups.Children.Add(border);
            card.Children.Add(new TextBlock { Text = p.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            foreach (var g in p.Groups)
            {
                card.Children.Add(new TextBlock { Text = g.Title, Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 2, 0, 6) });
                var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                foreach (var job in g.Jobs)
                {
                    var on = keep.TryGetValue(p.Id + "|" + job, out var k) ? k : g.OnByDefault;
                    var cb = new CheckBox { Content = job, IsChecked = on, Style = (Style)FindResource("ChoiceChip") };
                    _jobBoxes.Add((p, cb)); wrap.Children.Add(cb);
                }
                card.Children.Add(wrap);
            }
        }
    }

    // ---------- start ----------

    private static List<string> Split(string s) =>
        s.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length > 1).Distinct().ToList();

    private void OnStart(object sender, RoutedEventArgs e)
    {
        if (Province.SelectedItem is not string province) { Error.Text = "Önce il seç."; return; }
        var keepPlace = _districts.Count == 0 && D.Settings.SetupDone && D.Settings.Province == province;
        if (_districts.Count == 0 && !keepPlace) { Error.Text = "İlçe listesi alınamadı; biraz sonra tekrar dene."; return; }
        var fields = Presets.All.Where(p => _fieldBoxes[p.Id].IsChecked == true).ToList();
        var extra = Split(CustomJobs.Text);
        var wanted = _jobBoxes.Where(x => x.Box.IsChecked == true).Select(x => (string)x.Box.Content).Concat(extra).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (wanted.Count == 0) { Error.Text = "En az bir alan seç ya da aradığın işi yaz."; return; }
        // Only IT, with its suggestions as they are: the richer built-in IT rules. Anything else: the chosen phrases.
        var onlyIt = fields.Count == 1 && fields[0].Id == "bt" && _jobBoxes.All(x => x.Box.IsChecked == x.Field.Groups.First(g => g.Jobs.Contains((string)x.Box.Content)).OnByDefault);

        var s = D.Settings;
        var moved = false;
        if (!keepPlace)
        {
            var whole = District.SelectedIndex <= 0;
            var centre = whole ? _districts.FirstOrDefault(d => d.Name == province) ?? _districts[0] : _districts.First(d => d.Name == (string)District.SelectedItem);
            moved = !s.SetupDone || s.Province != province || Text.DistanceKm(s.HomeLat, s.HomeLon, centre.Lat, centre.Lon) > 5 || (whole ? 70 : 45) != s.RadiusKm;
            Regions.Apply(s, province, centre, _districts, whole);
        }

        if (onlyIt)
        {
            s.Field = "bt"; s.Wanted = []; s.MapExtras = []; s.ExtraKeywords = extra;
            s.BoardKeywords = ["bilgi işlem", "yazılım", "bilgisayar mühendisi", "bilişim", "IT", "sistem yöneticisi", "ERP"];
        }
        else
        {
            s.Field = "custom"; s.Wanted = wanted; s.ExtraKeywords = [];
            s.MapExtras = fields.SelectMany(f => f.MapExtras).Distinct().ToList();
            // Board searches: the most general phrases first (one word before many), at most eight.
            s.BoardKeywords = wanted.OrderBy(w => w.Split(' ').Length).Take(8).ToList();
        }

        if (moved)
        {
            // A new area: the old area's workplaces mean nothing here. Leads the user marked stay.
            D.Employers.Clear();
            D.LastOsm = null; D.LastZoneLists = null; D.DirectoryNextId = 1; D.DirectoryMaxId = 0;
            D.Leads.RemoveAll(l => l.State is LeadState.New or LeadState.Seen);
        }
        else
        {
            // Same area, new field: re-read everything with the new rules.
            D.Leads.RemoveAll(l => l.State is LeadState.New or LeadState.Seen);
            foreach (var emp in D.Employers) emp.LastScanned = null;
        }
        D.LastScan = null; // the main window scans right away
        s.SetupDone = true;
        Finder.Save();
        DialogResult = true;
    }
}
