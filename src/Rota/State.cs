using System.IO;
using Rota.Core;

namespace Rota;

/// <summary>
/// The app's data in memory. Real data is saved to %LOCALAPPDATA%\Rota; sample mode keeps a separate,
/// throw-away list that is never written anywhere and never mixes with real data.
/// </summary>
internal sealed class State
{
    public static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Rota.Core.AppId.Name);

    public Store Store { get; } = new(DataFolder);
    public RotaData Data { get; private set; }
    private RotaData? _demo;

    public State(bool demo)
    {
        Data = Store.Load();
        if (demo) EnterDemo();
        try { Suggestions.Announce(DataFolder); } catch (IOException) { }
        LoadSuggestions(save: true);
    }

    /// <summary>Apps on this PC that suggest jobs (see Suggestions). Empty for almost everyone; then Discover stays hidden.</summary>
    public List<Provider> Providers { get; private set; } = [];

    /// <summary>Reads the inbox (adds its jobs as Saved) and the providers' lists.</summary>
    public void LoadSuggestions(bool save = false)
    {
        var added = 0;
        try { added = Suggestions.ImportInbox(DataFolder, Data, Today); } catch (IOException) { }
        Providers = Suggestions.LoadProviders(DataFolder);
        if (added > 0 && !IsDemo) Store.Save(Data);
        if (!save) Changed?.Invoke();
    }

    public int OpenSuggestions => IsDemo ? 0 : Providers.Sum(p => p.Open(Data.Applications).Count());

    /// <summary>Accepting a suggestion adds it as a Saved application and tells the provider.</summary>
    public JobApplication Accept(Provider p, Suggestion s)
    {
        var a = s.ToApplication(p.Name);
        p.Saved.Add(s.Id);
        try { Suggestions.SaveDecisions(p); } catch (IOException) { }
        Add(a);
        return a;
    }

    public void Dismiss(Provider p, Suggestion s)
    {
        p.Dismissed.Add(s.Id);
        try { Suggestions.SaveDecisions(p); } catch (IOException) { }
        Changed?.Invoke();
    }

    public bool IsDemo => _demo is not null;
    public RotaData Current => _demo ?? Data;
    public List<JobApplication> Apps => Current.Applications;
    public DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public int ColdGap => Insights.LearnedGap(Apps);

    public event Action? Changed;

    public void EnterDemo() => _demo = SampleData.Create(Today);
    public void ExitDemo() { _demo = null; Changed?.Invoke(); }

    public NextStep? Next(JobApplication a) => FollowUp.Next(a, Today, ColdGap);

    public void Save()
    {
        if (!IsDemo) Store.Save(Data);
        Changed?.Invoke();
    }

    /// <summary>Adding a real application while in sample mode leaves sample mode first, so the two never mix.</summary>
    public void Add(JobApplication a)
    {
        if (IsDemo) _demo = null;
        a.Created = Today;
        if (a.History.Count == 0) a.History.Add(new StageChange { On = a.AppliedOn ?? Today, Stage = a.Stage });
        Data.Applications.Add(a);
        Save();
    }

    public void Remove(JobApplication a)
    {
        Current.Applications.Remove(a);
        Save();
    }

    public string CvText(string name) => Current.Cvs.FirstOrDefault(c => c.Name == name)?.Text ?? Current.Cvs.FirstOrDefault()?.Text ?? "";

    /// <summary>Recomputes the fit score from the chosen (or first) CV.</summary>
    public void Rescore(JobApplication a) => a.Fit = Skills.Fit(a.Skills, CvText(a.CvVersion))?.Score;
}
