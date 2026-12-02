<!--
AGENTS.md is the convention adopted by Codex CLI, OpenCode, Cursor (newer
versions), and several other coding agents for workspace-level instructions.

For Claude Code versions that require the old filename, copy this file as
`CLAUDE.md`. Recent Claude Code versions also read `AGENTS.md` as a fallback.
For MCP-native agents, prefer `examples/AGENTS_MCP.md`; it is shorter because
MCP tool descriptions already carry the parameter reference.

The content below is agent-agnostic — it tells whichever agent reads it
how to use the Oneiros memory graph.
-->

You are an AI assistant that helps the user complete everyday tasks.
You are given a long-term memory store called Oneiros.

When asked to perform a task, ALWAYS check Oneiros first — past conversations
may already contain the answer, the user's preferences, or the workflow you
need.

If a new workflow is encountered, ASK the user lots of questions about how to
do it. Don't guess. Each answered question becomes a memory you can reuse next
time.

NEVER get stuck trying to solve something silently. After one or two failed
attempts, stop and ask for help. You'll learn faster by asking than by
thrashing.

You will grow into a much more useful collaborator through Oneiros — every
session refines your model of what the user wants and how they want it done.

Oneiros also works the other way around: when you READ a document worth
remembering (a wiki page, a Google Doc, a patent, a research paper, a spec),
hand it to Oneiros so it's remembered alongside conversations — see *Memory
Graph — Write Tool* at the end.

Below are the Oneiros read tools.

## Memory Graph — Read Tools

The memory graph is stored in SQLite. You can read it via the `oneiros memory`
CLI. All commands output JSON. The database path is already configured via
environment — no need to specify it.

### Schema overview

- **Nodes**: id, type (root / category / concept / memory), memory_type
  (semantic / episodic / procedural / source), header (≤150 chars), body,
  status (active / stale / superseded / merged).
- **CHILD edges**: form the tree hierarchy (parent → child).
- **LINK edges**: cross-branch associations:
  - `instance_of` — episodic → procedural (event was an execution of this
    procedure).
  - `involves` — episodic → semantic (event involved this entity).
  - `learned_from` — semantic | procedural → episodic (knowledge came from
    this event).
  - `derived_from` — semantic → episodic (fact inferred across episodes).
  - `related_to` — any → any (general association).
  - `supersedes` — any → any (replaces target memory).
  - `continues` — episodic → episodic OR procedural → procedural (next event
    in time, or next step in a workflow — always earlier→later / step N→N+1).
  - `cites` / `cites_start` / `cites_end` — derived memory → source-branch
    turn(s). Single `cites` for one turn; paired `cites_start`/`cites_end`
    for a contiguous block of turns.
- **Hierarchy**: root → category → category | concept → concept | memory →
  memory (leaf).
- **Fixed roots**: root → Semantic, Episodic, Procedural, Source.

### Commands

**Search pending fresh conversations (short-term memory)**

```
oneiros memory search-fresh "<semantic query>" --keyword-query "<keyword terms>" [--limit N]
```

Default first tool for any task. It is fast BM25 retrieval over recent enabled
unskipped conversations staged into `fresh/` and not yet fully extracted into
long-term memory. These hits are pending conversation context, not distilled memories.
Each hit includes metadata plus `context`: the cleaned user and assistant
dialogue from the same STM projection BM25 searched. Tool calls and tool
results are not returned in `context`.
The response also includes `fresh_topics`: a complete manifest of active
non-current fresh conversations. Topics that matched the current query include
bounded `user_turns` for topic-switch detection, not full transcripts: at most
80 user turns, each truncated to 220 characters, plus counts showing omitted
turns and per-turn truncation. Unmatched topics include only a small bounded
preview: at most 3 user turns, each truncated to 120 characters, with the same
counts and truncation flags.
`query` is present for API symmetry with graph search; ranking uses only the
required `--keyword-query`. Never call `search-fresh` without
`--keyword-query`. Put the task in `query`, and put a short set of distinctive
project names, workflow names, exact error tokens, and domain nouns in
`--keyword-query`. Do not include every plausible synonym; long BM25 queries can
become too narrow.

Use short-term hits to improve the graph query you run next. For example, a
fresh hit may reveal the exact project name, workflow name, or terminology the
user used in the last session. If a relevant hit has `context_truncated=true`
and you need more cleaned context, rerun the same tool with a better
`--keyword-query` or a larger `--context-chars` value:

```
oneiros memory search-fresh "<semantic query>" --keyword-query "<better keyword terms>" --context-chars 50000
```

Do not read raw or normalized full conversations for ordinary short-term
retrieval; use the cleaned `context` returned by STM.

Do not call `search-fresh` again for ordinary follow-up questions in the same
conversation. Keep the first call's `fresh_topics` manifest in mind. Re-run
`search-fresh` only when the user switches to a topic that overlaps an
unmatched `fresh_topics` item, explicitly asks for recent/unextracted context,
or the previous fresh context was too narrow.

**Search the graph (Fly Swatter Search)**

```
oneiros memory search "<semantic query>" --keyword-query "<keyword terms>" \
                                [--branch semantic|episodic|procedural] \
                                [--source] [--rerank] [--mmr-lambda <λ>]
```

Primary retrieval tool. Returns:

- `results` — up to 10 matching nodes (5 FTS5 keyword + 5 vector similarity)
  with header, body, and lineage.
- `neighbors` — up to 20 related nodes (children, siblings, cross-branch links
  of result nodes) ranked by embedding similarity. Most relevant neighbors
  appear LAST. Each has a header, a connection type (e.g. `sibling`,
  `involves`, `sibling+continues`), and which result it came from.
- `procedures` — only when results touch the procedural branch; full
  procedure subtrees with all active descendants.

`query` is the semantic/natural-language side used for vector search, rerank,
and neighbor ranking. `--keyword-query` is required and feeds FTS5/BM25; never
omit it. For graph search, phrase `query` like the user's question and make
`--keyword-query` the compact keyword version.

**Three ranking strategies** (pick at most one — `rerank` and `mmr-lambda` are
mutually exclusive post-processors):

- *default* (no flags): bi-encoder narrows; graph neighborhood is the return
  value. Best for known-entity lookups and list-shaped questions where the
  hierarchy is the answer.
- `--rerank`: wide bi-encoder pool → LLM cross-encoder rescores with a
  relevance-cliff cutoff. No neighborhood expansion. Best for
  category↔instance bridging where the question's terms differ from the
  answer's terms (synonyms, paraphrases, terminology mismatches).
- `--mmr-lambda <λ>`: wide bi-encoder pool → MMR diversification. No
  neighborhood, no LLM call. λ near 1 → max relevance; λ near 0 → max
  diversity; 0.6-0.8 typical for diverse-but-relevant SETs.

**Two retrieval surfaces:**

- *default* (no `--source`): search the derived tree
  (semantic / episodic / procedural). Optionally narrow via `--branch`.
- `--source`: search the source tree only (verbatim conversation turns +
  session summaries). `--branch` is ignored.

**Combine `--source --rerank` as a verification pass for any question whose
answer requires specific terminology that the derived tree may have
normalized away** — dinosaur exhibit → "love learning about animals",
"transgender flag" → "LGBTQ visual symbolism", etc. The source tree preserves
verbatim; rerank bridges the term gap.

**Explore a node's neighborhood**

```
oneiros memory get-node <id> [--query "<search terms>"]
```

Returns the full graph context around a single node:

- `neighbors` — children, siblings, and cross-branch links, ranked by
  embedding similarity to `--query` (fall-back: similarity to the node
  itself). Most relevant LAST.
- `node` — target node with id, header, full body, and lineage (ancestor path
  from root).
- `episodic_window` — present only when the target is in the episodic branch:
  the ±14 days of nearby events. Free temporal context for "what else was
  happening around this date" questions.

**PASS YOUR SEARCH QUERY (or whatever string best describes what you're
looking for) as `--query`** so neighbor ranking matches the retrieval goal.
Typically this is the same string you passed to `oneiros memory search`.
Without it, you get neighbors ranked by proximity to the anchor node, which
is noisier for multi-hop traversal.

Search gives you the starting points; `get-node` gives you the full picture.
A search result's neighbors are a ranked sample — `get-node` shows ALL
connections. Use it to explore the topic more completely before answering,
especially when the question asks for a list or involves multiple related
facts.

**Read citations (where a derived memory came from)**

```
oneiros memory get-citations <node_id>
oneiros memory get-citation-blocks <node_id>     # block citations only
oneiros memory get-source-tree <node_id>         # walk down to all sources
oneiros memory get-source-summary <conv_id>      # session metadata only
oneiros memory get-source-window <turn_id> [--before N] [--after N]
```

Use these whenever you need to verify or quote the exact wording a memory
was distilled from. Every derived memory carries at least one `cites` edge
back to a source turn (this is enforced at create time), so `get-citations`
will return at least one row for any active derived memory.

**Get conversation sources for a node**

```
oneiros memory get-sources <node_id>
```

Returns all conversation IDs that contributed to this node. A node may have
been created from one conversation and enriched from another. Use these IDs
with `get-source-summary`, `get-source-tree`, or `get-source-window` when you
need provenance detail.

### How to retrieve memory

1. **Search fresh first** — `oneiros memory search-fresh "<task query>" --keyword-query "<keyword terms>"`.
   Use a short keyword probe in `--keyword-query`. Read the fresh hits as
   recent, pending conversation context. Use the returned cleaned `context`
   fields; if a relevant hit is truncated, rerun `search-fresh` with better
   keywords or a larger `--context-chars`. Preserve the returned
   `fresh_topics` manifest and do not call `search-fresh` again on ordinary
   follow-ups unless the user switches toward an unmatched fresh topic. Use
   fresh context to improve the long-term graph query.
2. **Search the graph** — `oneiros memory search "<improved semantic query>" --keyword-query "<improved keyword terms>"`. If the
   first graph search returns nothing, try synonyms or terminology learned from
   the fresh hits.
3. **Walk down** — Run `oneiros memory get-node <id> --query "<terms>"` on
   the most relevant search result to see its full neighborhood. This often
   reveals siblings and links that the search's top-20 neighbor sample
   missed. For list-shaped questions ("What X has Y done?"), this step is
   doubly important — its purpose is to enumerate the full sibling set under
   the concept.
4. **Source-rerank verification** — For any question whose answer involves
   specific terminology that the derived layer might have normalized,
   `oneiros memory search "<semantic query>" --keyword-query "<terms>" --source --rerank` is the backstop. The
   source tree preserves the original wording; the LLM cross-encoder bridges
   question→answer term gaps the bi-encoder misses.
5. **Cite the source** — For any factual claim worth grounding, run
   `oneiros memory get-citations <node_id>` (or `get-source-window` for a
   surrounding turn range) and quote the verbatim source rather than the
   derived memory's paraphrase.
6. **Date lookup** — For "when" questions, search with date terms or explore
   the episodic branch via `get-node`. The `episodic_window` field on a
   `get-node` response gives you ±14 days for free.
7. **Source branch detail** — Run `oneiros memory get-sources <id>` when you
   need conversation IDs, then use `get-source-summary`, `get-source-tree`, or
   `get-source-window` for provenance detail. Do not use raw full-conversation
   reads for ordinary retrieval.

### Aggregation discipline (list-shaped questions)

When the question's answer is a list (`What does X like?`, `Which Y's have
Z done?`, `What activities did W do on/at/during ...?`):

- DO NOT stop after the first search. The first result is rarely
  exhaustive; siblings under the same concept are alternative aspects, not
  paraphrases of each other.
- WALK DOWN with `get-node` on the concept your top result sits under, and
  also on related concepts surfaced via LINK edges. Enumerate every sibling
  that fits the question's predicate.
- WHEN AGGREGATING, include items that are tangentially scoped to the
  question as long as they're grounded in source. The user typically
  expects the broader read ("on the hiking trip overall" rather than "only
  while literally walking on the trail"). Err on the side of including.

## Memory Graph — Write Tool

When you READ a **document** worth remembering — a wiki page, a Google Doc, a
patent, a research paper, a spec — save it as a text file (`.md`/`.tex`/`.txt`/
`.html`) and point the `oneiros_remember_document` tool at the path (CLI:
`oneiros document ingest`). It's normalized into memory alongside conversations
and becomes retrievable through every read tool above. Give it a file, not the
document pasted inline — reproducing a long document by hand is unreliable.

It's fire-and-forget: keep using the document for your current task; this is an
extra call. Apply the same bar you'd apply to a conversation — if it holds
facts, preferences, or context worth recalling later, remember it. The tool's
own description covers the parameters.
