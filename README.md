<p align="center"><img src="src/RepeatRepeatLearn.UI/Assets/app-icon.png" width="96" alt="RepeatRepeatLearn logo"></p>

# RepeatRepeatLearn

**Repeat. Understand. Master.**

A cross-platform study app. Write your questions in a JSON, YAML or XML file (or several files),
open them, and practise in exams. Questions you get wrong come back until they stick.

<p>
<img src="docs/screenshots/library.png" width="49%" alt="Library page with a loaded question file and sidebar">
<img src="docs/screenshots/question.png" width="49%" alt="A question after a wrong answer, with hint and explanation">
</p>

## Features

- **A proper app layout:** a sidebar with **Library** (your question files) and **Study** (the exam in progress and
  its results) at the top, and **Settings** (how to study) and your **Account** at the bottom. The sidebar collapses
  to icons, and on a phone-sized window it is hidden: swipe right from the left side to roll it out. Leaving the Study page and coming
  back keeps your exam where you left it.
- **Whole subjects, too:** topics with formatted notes, formulas and quizzes, and a final exam. Import a subject as a
  folder or as a `.rrl` file (a zipped folder; works on the phone as well), update it later without losing your
  progress. See [docs/SUBJECTS.md](docs/SUBJECTS.md).
- **Question files in JSON, YAML or XML/XAML.** One format for all, documented in [docs/FORMAT.md](docs/FORMAT.md).
  Open several files at once to study them as one pool, and press **Reload** after editing a file.
- **Six question types:** single choice, multiple choice, true/false, typed answer, matching pairs ("connect")
  and flashcards (think → reveal → "I knew it" / "not yet").
- **In order or mixed.** Questions in file order or in random order; answer options can be mixed too.
- **Exams of any size.** E.g. 45 questions in exams of 10; **Next exam** moves through the pool and starts a
  new round after the last one.
- **While answering:**
  - **Check answer**, or **I don't know** to reveal the answer (it counts as a mistake to repeat).
  - **Hint** before answering, **explanation** after it.
  - **Show the correct answer right after checking**: an option. When it is off, a wrong answer can be tried again first.
- **At the end:** score, every question with your answer and the correct one, and then **Repeat mistakes**,
  **Repeat exam**, **Next exam** or back to the Library.
- **Remembers what you know.** Every answer is saved; questions come back for review on the right day (spaced
  repetition): soon after a mistake, later and later while you know them. **Review** the questions due today, practise
  your **weak spots**, and see how much of a pack or subject you have mastered. Signed in, the progress is kept in
  your account and follows you between your phone and your computer (offline answers are sent later).
- Light and dark theme (follows the system), keyboard shortcuts (Enter = check / next, 1–9 = pick an option),
  settings saved automatically as you change them.

## Platforms

| Platform                  | Status                                                                            |
| ------------------------- | --------------------------------------------------------------------------------- |
| Linux, Windows, macOS     | `src/RepeatRepeatLearn.Desktop`, ready to run                                     |
| Android                   | `src/RepeatRepeatLearn.Android`, needs the .NET Android workload (see below)      |
| iOS, browser (WebAssembly) | Not added yet; the shared UI already supports them (add a head project like Android's) |

Built with [.NET 10](https://dotnet.microsoft.com/) and [Avalonia UI 12](https://avaloniaui.net/).

## Run it

You need the .NET 10 SDK.

```bash
dotnet run --project src/RepeatRepeatLearn.Desktop
```

Open the **Library**, press **Try the demo** to see every question type, or open your own file. A question file, a `.rrl`
subject or a subject folder can also be given on the command line (this is also how "Open with…" works):

```bash
dotnet run --project src/RepeatRepeatLearn.Desktop -- samples/demo.yaml
```

To carry your own packs inside the app (handy on a phone), put them in a `subjects/` folder at the repository root.
Everything there is built into the app and listed in the Library under **Subjects**: a pack file loads with one tap
(`my-pack-1.yaml` is shown as "My Pack 1"), and a folder is a whole subject with topics, notes and quizzes
(see [docs/SUBJECTS.md](docs/SUBJECTS.md); press **Demo subject** in the Library to see one). The folder is
git-ignored, so your packs stay on your machine.

### A standalone program

```bash
# Linux (use win-x64 / osx-arm64 / osx-x64 for the others)
dotnet publish src/RepeatRepeatLearn.Desktop -c Release -r linux-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
./publish/linux-x64/RepeatRepeatLearn
```

### Android

```bash
dotnet workload install android      # once; needs the Android SDK
dotnet build src/RepeatRepeatLearn.Android -c Release
```

The Android project is not part of `RepeatRepeatLearn.slnx`, so building the solution works without the workload.

### Accounts and syncing

Sign-in and progress syncing use [Supabase](https://supabase.com) (project URL and public key in
`src/RepeatRepeatLearn.UI/Services/SupabaseConfig.cs`). The database tables for the progress are in
[`supabase/migrations`](supabase/migrations): run each file once in the Supabase dashboard (SQL Editor). Every learner
can read and change only their own rows. Without the tables the app still works; the Account page then says that the
progress could not be synced.

## Write your own questions

```yaml
title: Linux basics
questions:
  - question: Which command lists the files in a folder?
    options: [ls, cd, pwd]
    answer: ls
    hint: Short for "list".
    explanation: ls = list; cd = change directory; pwd = print working directory.

  - type: text
    question: Which command deletes a file?
    answer: rm

  - type: match
    question: Connect each command with what it does.
    pairs: { ls: list files, cd: change folder, pwd: show current folder }
```

The full reference, including JSON and XML, is in **[docs/FORMAT.md](docs/FORMAT.md)**; the demo pack is in
[samples/](samples) in all three formats. Mistakes in a file (a typo in a field name, an answer that is not one
of the options…) are listed in the Library; the rest of the file still works.

## Project layout

```
src/
  RepeatRepeatLearn.Core/      Loading files, checking answers, exams. No UI, unit-tested.
    Loading/                   JSON / YAML / XML → one plain tree → questions (PackMapper)
    Model/                     Question, QuestionPack
    Study/                     AnswerChecker, StudyCourse (pool → exams), Exam, ExamItem
  RepeatRepeatLearn.UI/        Avalonia views and view models shared by every platform
  RepeatRepeatLearn.Desktop/   Desktop launcher (Linux, Windows, macOS)
  RepeatRepeatLearn.Android/   Android launcher
tests/RepeatRepeatLearn.Core.Tests/
samples/                       Demo pack as YAML, JSON and XML, and a demo subject
subjects/                      Your own packs, bundled into the app (git-ignored)
supabase/migrations/           Database tables for syncing progress (run in the Supabase SQL editor)
docs/FORMAT.md                 Question file reference
docs/SUBJECTS.md               Subject folders: topics, notes and quizzes
```

## Tests

```bash
dotnet test --project tests/RepeatRepeatLearn.Core.Tests
```

The tests also load every example in `docs/FORMAT.md` and check that the three demo files give identical questions.

## License

[MIT](LICENSE). The UI icons are from [Material Design Icons](https://github.com/google/material-design-icons)
(Apache License 2.0); the Inter font comes with the Avalonia.Fonts.Inter package (SIL Open Font License).
