# Subject format

A **subject** is a course, for example one university subject. It is a folder split into **topics**. Every topic
can have **learning notes** (Markdown) and any number of **quizzes**. A quiz is an ordinary question file
([FORMAT.md](FORMAT.md)), so everything you already wrote keeps working.
[`samples/demo-subject/`](../samples/demo-subject) is a complete example.

```
subjects/
  analytic-math/                 ← a subject
    subject.yaml                 ← optional: title, description, order of topics
    01-basic-terms/              ← a topic
      notes.md                   ← its notes
      flashcards.yaml            ← its quizzes
      test.yaml
    02-descriptive-statistics/
      topic.yaml                 ← optional: title, which file is the notes, order of quizzes
      notes.md
      quiz.yaml
    extra-questions.yaml         ← a quiz file directly in the subject is a topic of its own
  web-stack-1.yaml               ← a quiz file next to the subjects is a subject with one topic
```

## Getting a subject into the app

In the Library:

- **Import a subject (.rrl, .zip)…** on every platform. A `.rrl` file is an ordinary zip of the subject's folder with
  another ending. On Android a `.rrl` file can also be opened straight from the file manager or a download.
- **Import a subject folder…** on a computer, for a folder that is not zipped.

To make a `.rrl` file, zip the subject's folder and rename the zip, or on Linux / macOS:

```bash
zip -r analytic-math.rrl analytic-math
```

The subject is **copied** into the app, so later changes to the original are not seen until you import it again. Importing a
subject with the same folder name replaces the old version (the app asks first) and **keeps your progress**: progress
belongs to the folder name, the file names and the question `id`s, so keep those the same. If a zip has no folder
around the subject, the name of the zip is used instead. Only question files, `.md` notes and pictures are copied.

An imported subject can be removed at the bottom of its page; its progress is kept in case you import it again.

Subjects can also be built into the app from the `subjects/` folder (see the README). An imported subject with the same
folder name is shown instead of the built-in one.

## Without any settings files

Everything has a sensible default, so a subject can be just folders and files:

- **Subject title:** the folder name made readable: `analytic-math` → "Analytic Math".
- **Topics:** every folder that has a `.md` file or a quiz file directly inside it. Folders with neither
  (for example a folder of images) are not topics.
- **Order of topics and quizzes:** by name, with numbers in the right order: `2-…` before `10-…`.
  Number the folders (`01-`, `02-`, …) to set the order.
- **Topic title:** the folder name without the leading number: `01-basic-terms` → "Basic Terms".
- **Notes:** `notes.md`, or the only `.md` file in the topic.
- **Quizzes:** every `.yaml`, `.yml`, `.json`, `.xml` and `.xaml` file in the topic. A quiz's title is the
  question file's `title`.
- **Final exam** (all topics mixed): offered when more than one topic has quizzes.

## `subject.yaml`

| Field         | Meaning                                                                                       |
| ------------- | --------------------------------------------------------------------------------------------- |
| `title`       | Name of the subject. Default: the folder name.                                                |
| `description` | A sentence or two about the subject.                                                          |
| `language`    | Language of the content, e.g. `sk` or `en`.                                                    |
| `topics`      | The order of the topics: folder names, or objects with `folder`, `title` and `description`.   |
| `finalExam`   | `false` to not offer the final exam, `true` to offer it even for one topic.                    |

```yaml
# subject.yaml
title: Analytic Math
description: Statistics and probability for the credit test.
language: sk
topics:
  - 01-basic-terms
  - folder: 02-descriptive-statistics
    title: Popisná štatistika
  - extra-questions
finalExam: true
```

A topic that is a quiz file can be listed with or without its extension (`extra-questions` or `extra-questions.yaml`).
A topic that exists but is not in `topics` is still shown, after the listed ones, and the Library reports it
so you notice. A `title` given here wins over the one in `topic.yaml`.

## `topic.yaml`

| Field         | Meaning                                                                              |
| ------------- | ------------------------------------------------------------------------------------ |
| `title`       | Name of the topic. Default: the folder name without its number.                      |
| `description` | A sentence or two about the topic.                                                   |
| `notes`       | The notes file, when it is not `notes.md`.                                           |
| `quizzes`     | The order of the quizzes: file names, with or without the extension.                 |

```yaml
# topic.yaml
title: Základné pojmy
description: What statistics is, populations and samples.
notes: lecture-1.md
quizzes: [flashcards, test]
```

## Notes

A topic's notes are a Markdown file. The app shows them formatted, with a table of contents built from the headings,
and **Practise this topic** at the end. What can be used:

```markdown
# Heading, ## Subheading, ### …
**bold**, *italic*, ~~struck out~~, `code`, H~2~O, x^2^, [a link](https://example.com), [a heading](#median)

- lists, and numbered lists (1. 2. 3.), also nested
> quotes

| Tables | with      |
| ------ | --------: |
| left   | and right |

![A picture next to notes.md](graf.png)

A formula in the text: $\bar{x} = \frac{1}{n}\sum x_i$, and on its own line:

$$
s^2 = \frac{1}{n}\sum_{i=1}^{n} (x_i - \bar{x})^2
$$
```

- **Pictures** (PNG, JPG, GIF, WebP) are looked up next to the notes file, also in subfolders (`img/graf.png`).
  Pictures from the web are not downloaded.
- **Formulas** are LaTeX, drawn by [CSharpMath](https://github.com/verybadcat/CSharpMath). The same `$…$` works in
  questions ([FORMAT.md](FORMAT.md#formulas)).
- **Headings** get an anchor: the heading in lower case, without accents, spaces as `-` ("## Medián a modus" →
  `median-a-modus`). Questions point to them with `see` ([FORMAT.md](FORMAT.md#questions-in-a-subject-see)).
- HTML is shown as text.

## JSON and XML

`subject` and `topic` files can be written in JSON or XML too (`subject.json`, `topic.xml`…), with the same fields
as in YAML. In XML, repeat `<topic>` and `<quiz>`:

```xml
<subject title="Analytic Math" language="sk">
  <topic>01-basic-terms</topic>
  <topic folder="02-descriptive-statistics" title="Popisná štatistika" />
</subject>
```

## Progress

The app remembers every answer and brings questions back for review on the right day (spaced repetition): soon after
a mistake, later and later while you keep knowing them. The subject page shows how much you have mastered, offers
**Review** for the questions due today and **Weak spots** for the ones you get wrong most, and can reset the progress.

Progress is kept by the question's file and `id`, so **give every question an `id`**: without one it is numbered by its
position, and adding a question in the middle would hand its progress to another question. The Library reports quiz
files with questions that have no id.

## When something is wrong

Nothing in a subject stops the rest from loading. A quiz file that cannot be read is skipped, a missing notes file
means a topic without notes, and an unknown field (usually a typo) is ignored. Each of these is listed with the
file it is about, the same way as problems in question files.
