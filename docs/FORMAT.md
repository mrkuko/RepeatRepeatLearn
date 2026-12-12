# Question file format

RepeatRepeatLearn reads question packs from **JSON**, **YAML** (`.yaml`, `.yml`) or **XML** (`.xml`, `.xaml`).
All three formats describe the same thing and follow the same rules; pick the one you like to write.
[`samples/`](../samples) has the same demo pack in every format.

You can open several files at once; their questions are studied together as one pool.
Edit a file while the app is open and press **Reload** to pick up the changes.

## A pack

| Field         | Required | Meaning                                       |
| ------------- | -------- | --------------------------------------------- |
| `title`       | no       | Shown in the Library.  Default: file name.   |
| `description` | no       | A sentence or two about the pack.             |
| `questions`   | **yes**  | The list of questions.                        |
| `shuffle`     | no       | `false`: always study the questions in file order, even when mixing is on (e.g. a glossary where every term builds on the ones before it). |

A file may also be just a list of questions (no title or description).

```yaml
title: Linux basics
description: Commands every beginner should know.
questions:
  - question: Which command lists the files in a folder?
    options: [ls, cd, pwd]
    answer: ls
```

## A question

| Field           | Meaning                                                                                           |
| --------------- | ------------------------------------------------------------------------------------------------- |
| `question`      | **Required.** The question text (`text` and `prompt` work too). Line breaks are kept.               |
| `type`          | `single`, `multiple`, `truefalse`, `text`, `match` or `flashcard`. Usually guessed, see below.     |
| `id`            | Optional unique name. Handy for finding a question when the app reports a problem.                |
| `options`       | Choices for `single` / `multiple` / `truefalse`.                                                  |
| `answer`        | The correct answer: one text, or a list (`answers` works too).                                    |
| `pairs`         | Left/right pairs for `match`.                                                                     |
| `hint`          | Shown when the learner presses **Hint** (if hints are switched on).                               |
| `explanation`   | Shown after answering: why the answer is what it is.                                              |
| `caseSensitive` | `text` only: `true` if capital letters must match. Default `false`.                               |
| `shuffle`       | `false` keeps the options in file order even when mixing is on (e.g. for "None of the above").    |
| `see`           | In a [subject](SUBJECTS.md): where the notes explain this question, for **Read in notes**.          |

### When `type` is left out

- has `pairs` → `match`
- has `options` → `single`, or `multiple` if more than one answer is correct
- has only an `answer` → `text`

`truefalse` and `flashcard` must be written out.

## Question types

### Single choice: one correct option

```yaml
- type: single
  question: Which planet is the largest?
  options: [Earth, Jupiter, Saturn]
  answer: Jupiter
```

### Multiple choice: every correct option must be picked

Name the correct options in `answer`…

```yaml
- type: multiple
  question: Which are prime?
  options: ["2", "4", "7"]
  answer: ["2", "7"]
```

…or mark them on the option itself (useful when options are long):

```yaml
  options:
    - text: "2"
      correct: true
    - "4"
    - text: "7"
      correct: true
```

The answer text must match an option (capital letters and extra spaces do not matter).

### True / false

```yaml
- type: truefalse
  question: Water boils at 100 °C at sea level.
  answer: true          # or false (yes / no work too)
```

The buttons read *True* / *False*. For other labels give exactly two options, the "true" one first:
`options: [Pravda, Nepravda]`.

### Typed answer

```yaml
- type: text
  question: What is the capital of Slovakia?
  answer: [Bratislava, Pressburg]   # every spelling you accept
```

Leading/trailing spaces, double spaces and capital letters are ignored (unless `caseSensitive: true`).

### Match ("connect")

```yaml
- type: match
  question: Connect each command with what it does.
  pairs:
    - left: ls
      right: list files
    - left: cd
      right: change folder
```

A short form works too: `pairs: { ls: list files, cd: change folder }`.
The right-hand side is always shown mixed. Two left items may share the same right side.

### Flashcard: think, reveal, rate yourself

```yaml
- type: flashcard
  question: What is photosynthesis?
  answer: How plants turn light, water and CO₂ into sugar and oxygen.
```

## Formulas

Write formulas in LaTeX between dollar signs, in the question, the options, the answer, the hint or the explanation:
`$x^2$` inside the text, `$$\frac{a}{b}$$` larger. A dollar sign only starts a formula when a non-space follows it and
only ends one after a non-space, so "$5 and $10" stays plain text; write `\$` for a dollar sign that must stay one.

```yaml
- question: 'What is $\sqrt{16}$?'
  options: ["$2$", "$4$", "$8$"]
  answer: "$4$"
  explanation: $\sqrt{16} = 4$, because $4^2 = 16$.
```

In YAML, put a text that starts with `$` or contains `: ` in quotes, and use single quotes (`'…'`) when it
contains a backslash: in double quotes YAML would read `\s` as an escape.

## Questions in a subject: `see`

In a [subject](SUBJECTS.md), every question offers **Read in notes** after answering: it opens the notes of the
question's topic. `see` makes it open at the right heading:

```yaml
- question: Which value splits the sorted data in half?
  options: [mean, median, mode]
  answer: median
  see: median            # the heading "Medián" of this topic's notes (accents and case do not matter)
```

`see: 02-water#boiling` points to a heading of another topic, `see: 02-water` to the start of its notes. The Library
reports a `see` that leads nowhere.

## The same in JSON

```json
{
  "title": "Linux basics",
  "questions": [
    { "question": "Which command lists files?", "options": ["ls", "cd"], "answer": "ls" },
    { "type": "match", "question": "Connect", "pairs": { "ls": "list files", "cd": "change folder" } }
  ]
}
```

Comments (`//`, `/* */`) and trailing commas are allowed.

## The same in XML / XAML

Attributes and child elements are interchangeable (`<question type="text">` = `<question><type>text</type>…`).
Repeat `<option>`, `<answer>` and `<pair>` for lists; element names are not case-sensitive.

```xml
<pack title="Linux basics">
  <question id="ls">
    <text>Which command lists files?</text>
    <option correct="true">ls</option>
    <option>cd</option>
    <hint>Short for "list".</hint>
  </question>

  <question type="text">
    <text>What is the capital of Slovakia?</text>
    <answer>Bratislava</answer>
  </question>

  <question type="match">
    <text>Connect each command with what it does.</text>
    <pair left="ls" right="list files" />
    <pair left="cd" right="change folder" />
  </question>
</pack>
```

Indentation inside multi-line elements is removed, so you can indent freely.
DTDs (`<!DOCTYPE …>`) are refused for safety.

## When something is wrong

- A file that cannot be read at all (broken JSON/YAML/XML) shows an error with the line number.
- A single broken question (no answer, an answer that is not one of the options, …) is **skipped**;
  the Library page lists every skipped question and every unknown field (usually a typo) so you can fix the file.
