# Rota

A private, local-first job application tracker for Windows — that tells you what to do next.

- **Smart add** — paste a job link or the posting text; company, role, location, deadline and skills fill themselves in.
- **Today** — one ordered list of what needs you: follow-ups, thank-you notes, interview prep, deadlines. Timed from published reply data, then from your own.
- **Fit score** — compares each posting with your CV and names the missing keywords.
- **Message drafts** — polite follow-up, thank-you, offer and withdrawal notes in Turkish or English, filled in for you.
- **Interview prep** — likely questions from the posting's skills, plus the classics and questions to ask.
- **Insights** — funnel, reply rate by source and CV version, where you get stuck, offers side by side.
- **Email status** — drop a saved `.eml` and Rota suggests the new status. Read on your computer only.
- Board with drag and drop, list view, per-application folders, Word → PDF, duplicate warnings, weekly rhythm.

## Privacy

All data lives in `%LOCALAPPDATA%\Rota` on your computer. No account, no cloud, no telemetry. The network is used only when you ask Rota to read a job link, and once a day to check this repository's GitHub Releases for an update (it sends nothing but "Rota/version"; write `off` into `%LOCALAPPDATA%\Rota\updates.txt` to turn it off). Updates install silently when Rota closes. Nothing personal is ever part of this repository.

## Build

Requires the .NET 10 SDK.

```
dotnet build
dotnet test
tools\build-setup.ps1   # installer (Inno Setup 6)
```

`Rota.exe --demo` opens a separate sample mode with made-up companies; it never touches real data.

## License

MIT
