# 1515. Comments and Markdown prose fill their lines to 120 columns, and the Definition of Done checks the paragraphs a change touches

- **Status:** Accepted
- **Date:** 2026-11-16
- **Deciders:** NCode Group

## Context

Comments and Markdown prose are text that no formatter rewraps, and their width and fill are a recurring finding in
review. Four forces shape the rule:

- **Review alone enforces it.** Review rounds on pull request [#851](https://github.com/NCodeGroup/Identity/pull/851)
  spent many findings on the width and the fill of doc comments, work a tool can decide. Reviews of three more pull
  requests found Markdown paragraphs, such as a README's and a changelog entry's, and `//` comments left short or past
  120 columns, each fixed by hand, while the `///` paragraphs a check covered drew no such finding
  ([#1099](https://github.com/NCodeGroup/Identity/issues/1099)).
- **No formatter rewraps a comment or a Markdown paragraph.** CSharpier and Prettier format code at 100 columns and
  leave comments as written, and Prettier, which the frontend gate runs over `frontend`'s Markdown, keeps prose line
  breaks as written.
- **The frontend's dominant comment width is 120.** More frontend files wrap their comments at 120 columns than at any
  other width, and 120 is the width the C# rule names.
- **The tree holds lines no check has seen.** Many `///`, JSDoc, `//` and Markdown lines are under-filled or run past
  120 columns, so a gate over the whole tree fails on lines no change touches.

## Decision

**A doc comment, a `//` comment and a Markdown paragraph fill their lines to 120 columns, and the Definition of Done
checks the paragraphs a change adds or edits.**

1. **One width, 120, for C# `///`, TypeScript JSDoc, `//` comments and Markdown prose.** Each paragraph fills its lines
   with as many whole words as fit, and no line runs past 120 columns. A `{@link …}`, a Markdown link and a backtick
   code span count as one word, together with any punctuation joined to them, and a code block is neither checked nor
   reflowed. A line that holds one such word alone may run past 120 columns, and so may two C# forms: the standard
   `<param name="cancellationToken">` sentence, which reads the same on every member, and a `<response>` element, whose
   text is the response description in the served OpenAPI document.
2. **A `//` paragraph is a run of `//` lines at one indent in a C# or TypeScript file.** A line whose text starts with
   white space or holds two spaces in a row keeps its layout, as a sample or an aligned listing does, and so do a fenced
   code block, a directive such as `ReSharper` or `eslint-disable-next-line`, the file header's `Copyright` and
   `SPDX-License-Identifier` lines, and a citation line, `// See ADR-NNNN` or `// See <owner>/<repo> ADR-NNNN`, which
   keeps its link on its line. A line that starts with a list marker starts a paragraph of its own, and a line inside a
   C# raw string literal is no comment.
3. **A Markdown paragraph is a paragraph, a list item or a blockquote's paragraph, and it keeps its prefix on every
   line.** A heading, a table row, a fenced or indented code block, an HTML line or comment, a link reference
   definition, a callout's `[!NOTE]` line, a thematic break, the front matter, a hard break and a metadata line of a
   decision record's header, such as `- **Status:** Accepted`, which `build/adr-index.ps1` reads whole, keep their
   lines. The files the project template owns keep the template's layout and are not checked, and neither is
   `frontend/AGENTS.md`, which `turbo` writes, or a file in a `vendor` folder.
4. **`build/doc-comment-fill.ps1` checks the paragraphs a change adds or edits.** It measures from the merge base of
   `HEAD` and `-Base`, and `-Fix` reflows the paragraphs it reports, except one whose reflow would start a line with a
   word that opens a block, such as a list marker, which it leaves as written. `-All` checks every paragraph in scope.
5. **The Definition of Done runs it as a build-free stage.** The `doc comment fill` stage of `build/dod.ps1` runs the
   script after its own fixture tests.
6. **`/audit-conventions` runs `-All`,** so the paragraphs no change has touched surface in an audit, not in review.

`.github/instructions/csharp-production.instructions.md`, `.github/instructions/frontend.instructions.md` and
`.github/instructions/markdown.instructions.md` hold the rules.

## Options considered

- **Review only.** Rejected: every round spends findings on a rule a tool decides.
- **Check the doc comments and review the rest.** Rejected: reviews kept finding the `//` comments and the Markdown
  paragraphs that no check covered.
- **Gate the whole tree.** Rejected: the gate would fail on thousands of lines outside any change, so the rule is
  checked where a change touches a paragraph and the rest is refilled by a follow-up.
- **100 columns for the frontend.** Rejected: C# and TypeScript would hold two widths, and most frontend comments sit at
  120 columns.
- **An analyzer, an ESLint rule or a Markdown linter.** Rejected: none fills a comment or a paragraph, and C#,
  TypeScript and Markdown would need three rules.

## Consequences

- A change refills the paragraphs it touches, and `-Fix` does it without a hand edit.
- The gate needs the merge base, so it runs on a checkout with full history; every workflow that runs the gate checks
  out with `fetch-depth: 0`.
- The paragraphs no change touches stay as written until a follow-up refills them, and `/audit-conventions` lists them.
- A code block is neither checked nor reflowed, so its author keeps a sample's lines within 120 columns by hand.
- A `//` line keeps its layout when its text starts with white space or holds two spaces in a row, so an aligned listing
  keeps its columns.
- The script names the Markdown files the project template owns, so a template update that adds one to a new folder adds
  it to that list.

## References

- `build/doc-comment-fill.ps1`
- `build/dod.ps1`
- `.github/instructions/csharp-production.instructions.md` §10
- `.github/instructions/frontend.instructions.md`
- `.github/instructions/markdown.instructions.md`
