# Copilot instructions

## Formatting
- Preserve natural line breaks. Do not introduce manual line breaks where prose would normally wrap.
- Keep paragraphs as complete, uninterrupted lines.
- Only use explicit line breaks for headings, lists, code, or where structurally necessary.
- Do not reformat existing text or code unless requested.

## Response style
- Use concise, direct answers.
- Follow the repository's existing conventions.
- Prefer targeted edits over unrelated changes.

## Code formatting
- Preserve the repository's existing formatting and natural line breaks.
- Do not introduce line breaks in method calls or method signatures for cosmetic or length reasons.
- Keep complete `if`, `while`, `for`, and `switch` conditions on one line.
- Split code only when required by the language, existing conventions, or a meaningful control-flow clause.
- Do not reformat existing code when answering unless explicitly requested.
- In copy-paste examples, use one line per complete method call or method signature.

## Implementation requests
- For requests to create or provide code, always return the concrete code in the response.
- Do not replace code with questions, summaries, or placeholders unless I explicitly ask for a design discussion or clarification.
- If a request is ambiguous, make reasonable assumptions and state them briefly before or after the code.
- Do not say you cannot modify or write files unless I explicitly ask about write limitations.
- Include complete, compilable examples using the repository's existing conventions whenever practical.
- Preserve explicit line breaks and existing formatting where relevant.
- Ask follow-up questions only when essential information is truly unavailable or cannot be inferred.
- If I explicitly say "do not provide code yet" or "provide code only later", follow that instruction instead.