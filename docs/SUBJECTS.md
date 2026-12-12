# Subject format

> **Work in progress.** The app shows the subjects bundled from `subjects/` (see the README) and the demo subject
> (Library → **Demo subject**). Opening a subject folder from disk, formatted notes and progress are not there yet.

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

## JSON and XML

`subject` and `topic` files can be written in JSON or XML too (`subject.json`, `topic.xml`…), with the same fields
as in YAML. In XML, repeat `<topic>` and `<quiz>`:

```xml
<subject title="Analytic Math" language="sk">
  <topic>01-basic-terms</topic>
  <topic folder="02-descriptive-statistics" title="Popisná štatistika" />
</subject>
```

## When something is wrong

Nothing in a subject stops the rest from loading. A quiz file that cannot be read is skipped, a missing notes file
means a topic without notes, and an unknown field (usually a typo) is ignored. Each of these is listed with the
file it is about, the same way as problems in question files.
