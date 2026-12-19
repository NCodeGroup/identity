---
description: "NCode.Identity Markdown conventions — how the prose of the repository's Markdown files fills its lines."
applyTo: "**/*.md"
---

# Markdown

- ✅ **Prose fills its lines to 120 columns, as a doc comment does.** A paragraph, list item or blockquote fills each
  line with as many whole words as fit within 120 columns and keeps its prefix on every line: a list item's marker and
  continuation indent, a blockquote's `> `. A link `[text](target)` and a backtick code span each count as one word,
  together with any punctuation joined to them, so a link longer than the room a line has sits alone on its line. A
  heading, a table row, a fenced or indented code block, an HTML line, a link reference definition, a callout's
  `[!NOTE]` line, the front matter, a hard break (two trailing spaces) and a metadata line of a decision record's
  header, such as `- **Status:** Accepted`, which `build/adr-index.ps1` reads whole, keep their lines; outside them,
  only a line that holds such a link alone runs past 120 columns. The `doc comment fill` stage of
  [`build/dod.ps1`](../../build/dod.ps1) runs [`build/doc-comment-fill.ps1`](../../build/doc-comment-fill.ps1), which
  fails a paragraph that a change adds or edits, measured from its merge base, when a line runs past 120 columns or
  leaves room for the next line's first word; `-Fix` reflows those paragraphs and `-All` lists the whole tree. See
  [ADR-1515](../../docs/decisions/1515-comments-and-markdown-prose-fill-their-lines-to-120-columns-and-the-definition-of-done-checks-the-paragraphs-a-change-touches.md).
- 👁 **A change refills each paragraph it edits, and only those.** A name or a sentence that lengthens or shortens a
  line refills its whole paragraph, so no line keeps room for the next line's first word; a paragraph the change does
  not edit keeps its lines. The files the project template owns, which `AGENTS.md` lists, keep the template's layout,
  and the check skips them, as it skips `frontend/AGENTS.md`, which `turbo` writes, and every file in a `vendor` folder.
