# Chinese Dictionary English Glossary Frequency Sorter

A .NET console tool that builds a SQLite dictionary from [CC-CEDICT](https://www.mdbg.net/chinese/dictionary?page=cedict) for use in an Android app. English definitions are merged, sorted (everyday meanings before surname / variant / classifier notes), and written to a single database file.

## Projects in this repository

| Project | What it makes | Needs |
|---------|---------------|-------|
| `Chinese Dictionary English glossary frequency sorter` (main) | `data/output/cedict.sqlite`: the dictionary | CC-CEDICT; optional rime-essay frequencies and AI answers |
| `Example Sentences` | `data/output/examples.db`: up to 3 example sentences per word, from Tatoeba; also `word_pairs.tsv` (next-word counts) | the main project's output + Tatoeba downloads ([details](#example-sentences-second-project)) |
| `Chinese Text` (library) | Shared Chinese text tools: jieba-style word splitting | used by `Example Sentences` |
| `AI Glosses` | `data/ai/ai_glosses.sqlite`: a local AI's choice of the best meaning and a short form per common word, merged by the main project | the main project's output + Ollama or another local model server ([details](#ai-chosen-meanings-third-project)) |

Typical order: main project → `AI Glosses` (once, then only for new words) → main project again → `Example Sentences`.

## What this tool does

1. Parse CC-CEDICT lines (numbered pinyin → diacritic tone marks, names keep their capital)  
2. Merge CC-CEDICT lines only when **both** simplified and traditional match  
3. Proper nouns: clean references, mark places and surnames, resolve `see …` (see below)  
4. **Canonical simplified:** if multiple rows share the same simplified (e.g. 玩/玩 and 玩/翫), keep `simplified` only on the best-scoring row; others get `simplified = ""` (empty string) so simplified-only keyboard lookup hits one headword  
5. Sort English glosses by heuristic score (common words and short glosses first; metadata/classifier/surname glosses last)  
6. Write SQLite with indexes  

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Optional, for `AI Glosses`: [Ollama](https://ollama.com) with a model such as `qwen2.5:7b` (or an OpenAI-compatible server such as AMD Lemonade)

## Quick start

1. Clone this repository.
2. Download CC-CEDICT (UTF-8, simplified + traditional) from [MDBG CC-CEDICT export](https://www.mdbg.net/chinese/export/cedict/).
3. Save the file as `data/input/cedict_ts.u8` (create the folder if needed).
4. From the repository root, run:

```bash
dotnet run --project "Chinese Dictionary English glossary frequency sorter"
```

5. Copy `data/output/cedict.sqlite` into your Android project (BananaBoard builds its `dict.db` from it).

Input and output files are **not** included in the repo (see `.gitignore`). You must provide CC-CEDICT yourself.

## Configuration

Edit `Chinese Dictionary English glossary frequency sorter/appsettings.json`:

| Setting | Default | Description |
|---------|---------|-------------|
| `CedictInput` | `data/input/cedict_ts.u8` | Path to CC-CEDICT `.u8` file |
| `SqliteOutput` | `data/output/cedict.sqlite` | Output SQLite path |
| `FrequencyInput` | `data/input/frequency/essay.txt` | Optional word frequency list for choosing main rows (see below) |
| `AiGlosses` | `data/ai/ai_glosses.sqlite` | Optional answers from the `AI Glosses` project (see below) |

Paths are relative to the repository root (folder containing the `.sln` file).

## Database schema

Table `entries`:

| Column | Description |
|--------|-------------|
| `simplified` | Simplified Chinese lookup key; empty string when this row is a secondary traditional form for the same simplified (see canonical simplified step) |
| `traditional` | Traditional Chinese (lookup key; use when `simplified` is empty) |
| `pinyin` | Tone-marked pinyin (converted from CC-CEDICT numbered form, e.g. `ni3 hao3` → `nǐ hǎo`, `Zhong1 guo2` → `Zhōng guó`; names keep their capital letter; multiple readings joined with `\|`) |
| `definitionsInEnglish` | Glosses joined with `\|` (any `;` in source text is normalized to `\|`), sorted by score (highest first) |
| `kind` | `common`, `surname`, `place` or `name` (see Proper nouns below) |
| `shortGloss` | 1–3 learner meanings for under a keyboard candidate (住 → `to live`), or empty (see Common words below) |

Indexes: unique `(simplified, traditional)` when `simplified` is not empty; lookups on `simplified` and `traditional`. Multiple secondary rows may use `simplified = ''` with the same `traditional` (they are excluded from the unique index).

**玩 example:** CC-CEDICT has 玩/翫 (variant note) and 玩/玩 (to play, toy, …). Definitions stay on two rows, but after canonical simplified assignment:

| simplified | traditional | Role |
|------------|-------------|------|
| 玩 | 玩 | Primary row (higher gloss scores) |
| *(empty)* | 翫 | Secondary form; lookup by `traditional` only |

Keyboard query `WHERE simplified = '玩'` returns one primary entry. Query `WHERE traditional = '翫'` still finds the variant row.

## Proper nouns: places and `see …` references

CC-CEDICT gives many places only a cross-reference: 深圳 is just `see 深圳市[Shen1 zhen4 Shi4]`. The sorter now (code in `ProperNouns/`, spec sections 5.4, 6.2, 6.3):

1. **Cleans references** in every gloss: `廣東省|广东省[Guang3 dong1 Sheng3]` → `广东省`, `CL:個|个[ge4]` → `CL:个`. This also removes the `|` inside references that clashed with the `|` separator.
2. **Sets `kind`:** a word whose readings all have a capital letter in CC-CEDICT is a name: `surname` if a gloss starts with "surname", `place` if a gloss mentions a city, province, county, capital, Taiwan… (or the word ends in 国), else `name`. Everything else is `common`.
3. **Puts a place's English name first:** 北京 → `Beijing` | `municipality, capital of the People's Republic of China` (no "(short name 京)", no Chinese repeating the English name). Places keep this order; other words are still sorted by score.
4. **Follows `see X`:** the reference is replaced by X's meanings (one hop). 深圳 → `Shenzhen` | `sub-provincial city in Guangdong Province`. With several targets, provinces and cities come before districts and counties: 新北 → `New Taipei City` first. References that can't be found stay, cleaned (`see 某某`).
5. **Learns more places:** countries and cities with a bare English name (挪威 "Norway", 纽约 "New York") become places when other place glosses name them ("Oslo, capital of Norway", "Albany, New York"); "Chicago, USA" splits into `Chicago` | `USA`.
6. **Surnames** (list in `Sorting/Data/Surnames.cs`, spec 6.1): 陈, 李, 王, 林… start with "surname Chen" (`kind = surname`); everyday words that are also surnames keep their everyday meaning first and the surname second (黄 → `yellow`, `surname Huang`).

### Main row per simplified form

When several rows share a simplified form, the main row is the one people use most: 了 → 了 (the particle, not 瞭), 发 → 發 (not 髮), 后 → 後, 里 → 裡, 须 → 須. Usage comes from an optional frequency list, `FrequencyInput` in `appsettings.json` (default `data/input/frequency/essay.txt`: [rime-essay](https://github.com/rime/rime-essay)'s `essay.txt`, word + tab + weight, LGPL-3.0, only read at build time). A variant row's usage counts for the row it points to (裏 → 裡). Without the list, the number of CC-CEDICT words using each form is used instead.

## Common words: hand-picked meanings

For the ~500 most used characters, CC-CEDICT's first meaning is often not the one a learner needs (住 "to stop", 在 "to exist"). `Sorting/Data/common-glosses.tsv` picks, from CC-CEDICT's own meanings, which one to list first (住 → "to live; to reside; to stay") and adds a short form for `shortGloss` (在 → `at; in`). Edit the file to change or add words; the sorter prints any row whose chosen meaning it can't find. Surnames are left to the surname list.

## Gloss ranking (heuristic scores)

Each gloss gets a score in `[0, 1]` from `GlossScorer` (see [`GlossScorer.cs`](Chinese Dictionary English glossary frequency sorter/Sorting/GlossScorer.cs)):

**Formula:** `Base (0.50) + simplicity + position + POS bonus − penalties`, then clamped.

| Component | Effect |
|-----------|--------|
| Simplicity | 1 word +0.18, 2 words +0.10 |
| Position | 1st +0.10, 2nd +0.06, 3rd +0.03 |
| POS | starts with `to ` +0.08; single-word noun +0.06 |
| Metadata | `surname`, `CL:`, `classifier`, `variant of`, `archaic`, etc. −0.25 to −0.80 |
| Complexity | long gloss, semicolons, parentheses, many commas |

Glosses are sorted **descending by score** (stable tie-break: original CC-CEDICT order). Goal: best learner-facing primary gloss first, not linguistic perfection.

| Score | Typical use |
|-------|-------------|
| 0.90+ | excellent primary gloss |
| 0.75+ | strong |
| 0.60+ | acceptable |
| &lt;0.40 | likely metadata/noise |

`RankedGloss` (`Gloss`, `Score`, `SourceIndex`) is available via `DefinitionSorter.Rank()` for debugging or tooling.

## Character gloss overrides (optional)

When heuristics are wrong for a headword, add entries to [`CharacterGlossOrderRules.cs`](Chinese Dictionary English glossary frequency sorter/Sorting/CharacterRules/CharacterGlossOrderRules.cs). These **pin** matching glosses first; the rest are score-sorted.

- `Simplified` (required), optional `Traditional` (`null` = any traditional form)
- `PriorityGlosses` — case-insensitive exact or `"{key} "` prefix match

Semicolon normalization (`;` → `|`) runs when glosses are joined for SQLite.

## Example sentences (second project)

`Example Sentences` builds `data/output/examples.db`: up to 3 short example sentences, in Chinese (Simplified and Traditional, Taiwan forms) with English, for each word in the dictionary. Sentences come from [Tatoeba](https://tatoeba.org).

1. Run the sorter first (the builder reads `data/output/cedict.sqlite` to split sentences into words).
2. Download these files from <https://downloads.tatoeba.org/exports/> into `data/input/tatoeba/` (keep them compressed):
   - `per_language/cmn/cmn_sentences_detailed.tsv.bz2`
   - `per_language/cmn/cmn-eng_links.tsv.bz2`
   - `per_language/cmn/cmn_tags.tsv.bz2`
   - `per_language/eng/eng_sentences_detailed.tsv.bz2`
   - `user_languages.tar.bz2`
3. Optional but recommended: download jieba's word list [dict.txt.big](https://github.com/fxsjy/jieba/raw/master/extra_dict/dict.txt.big) into `data/input/jieba/`. Without it, a simpler splitter is used.
4. Run:

```bash
dotnet run --project "Example Sentences"
```

What it keeps (settings in `Example Sentences/appsettings.json`, section `Selection`):

- Only sentences with an English translation, 3 to 25 Chinese characters long.
- No sentences with Tatoeba's stock names (汤姆, 玛丽 / Tom, Mary), with tags asking for a check or fix, or with Latin letters. Latin letters are allowed inside a dictionary word (卡拉OK, AA制) and for the slang in `AllowedLatinWords` (APP, SB, WC, OK, …).
- The same sentence only once.

How sentences are ranked for a word: about 10 characters long is best, common words beat rare ones (word counts over all kept sentences), and sentences by native speakers (Tatoeba profile) get a bonus. The English shown is by a native English speaker where possible.

How sentences are split into words: jieba's method (the `Chinese Text` project) picks the split whose words are most common together, so 研究生命 is 研究 + 生命 and 我们在地上 is 在 + 地上. Dictionary words jieba doesn't know (好用) get their count from rime-essay. Then neighbouring pieces that together form a dictionary word are joined back (美国 + 人 → 美国人), and proverbs written with a comma (种瓜得瓜，种豆得豆) stay whole. Without jieba's word list, the fewest-pieces splitter is used.

Both scripts come from the author's text with [OpenCC](https://github.com/BYVoid/OpenCC)'s dictionaries (in `Example Sentences/OpenCC`, Apache-2.0).

### `word_pairs.tsv` (next-word counts)

The same run also writes `data/output/word_pairs.tsv`: how often each word follows another in Tatoeba's Chinese sentences (`我们	在	203`), for BananaBoard's next-word suggestions. It uses every Chinese sentence (also those without English) except the excluded names and tags, split with the same splitter; punctuation, numbers and Latin letters break the chain, and pairs seen only once are left out. Set `Paths:WordPairs` to empty to skip it.

### `examples.db`

| Table | Columns |
|-------|---------|
| `sentences` | `id` (Tatoeba id), `simplified`, `traditional`, `english`, `chinese_author`, `english_id`, `english_author` |
| `word_examples` | `word` (Simplified or Traditional form), `rank` (0 = best), `sentence` |
| `info` | licence, source and download date |

Look up a word: `SELECT s.* FROM word_examples w JOIN sentences s ON s.id = w.sentence WHERE w.word = ? ORDER BY w.rank`.

### Tatoeba licence

Tatoeba sentences are under [CC BY 2.0 FR](https://creativecommons.org/licenses/by/2.0/fr/): commercial use is fine and there is no share-alike, but **each sentence's author must be credited**. Show e.g. "Tatoeba #12345 · author" with a sentence (link: `https://tatoeba.org/sentences/show/<id>`), and credit Tatoeba in the app. `examples.db` is separate from the CC-CEDICT database because their licences differ. Tatoeba audio and transcriptions are not used.

## AI-chosen meanings (third project)

`AI Glosses` asks a local model ([Ollama](https://ollama.com), default `qwen2.5:7b`) to **choose**, for the most common words, which CC-CEDICT meaning a learner needs and a 1–3 word short form (spec sections 8 and 13.2). It never writes new meanings: answers that pick a meaning number that doesn't exist, use more than 3 words, contain Chinese or dictionary notes ("variant", "see", "CL:") are rejected and logged.

With Ollama, the program starts the server itself (`ollama serve`) with the settings in `Ollama:ServerEnvironment` (by default `OLLAMA_VULKAN=1` and `OLLAMA_IGPU_ENABLE=1`, so an AMD integrated GPU is used). An Ollama already running (the tray app) is stopped first, because it would be on the CPU without those settings. When a batch times out or the server stops, Ollama is restarted and the batch asked again (up to `MaxRestarts` times). After the first answer it says whether the model runs on the GPU. Ollama's output goes to `data/ai/ollama.log`; set `ManageServer` to `false` to run Ollama yourself.

**On a RunPod GPU Pod**: set up Ollama on the Pod and an SSH tunnel with [AI Glosses/RUNPOD.md](AI%20Glosses/RUNPOD.md) (a general guide). Then add a server to `Servers` with `"Provider": "ollama"`, `"Url": "http://localhost:11435"`, `"ManageServer": false` and `"Parallel"` equal to the Pod's `OLLAMA_NUM_PARALLEL`. Keep the tunnel window open while AI Glosses runs; the output marks that server's batches with its `Name`.

**On RunPod Serverless**: deploy a Serverless vLLM endpoint on [RunPod](https://www.runpod.io) with the model `Qwen/Qwen2.5-7B-Instruct` (or a bigger one), then in `appsettings.json` set `Provider` to `runpod`, `Url` to `https://api.runpod.ai/v2/ENDPOINT_ID/openai/v1` with your endpoint ID, and `Model` to the same Hugging Face name. Put your RunPod API key in the environment variable named by `ApiKeyVariable` (default `RUNPOD_API_KEY`), never in the file. `Parallel` sends that many batches at once (8 suits one cloud GPU); failed requests are retried after 30 seconds, up to `MaxRestarts` times. 
**Several servers at once**: list them under `Servers` in `appsettings.json` (each with the same settings as above, plus a `Name` for the output). They share one queue: each server takes the next batch when it's free, so the faster one does more. A server that stops answering (after `MaxRestarts` tries) is dropped and its batch goes back to the others; a server that can't start (no API key, Ollama missing) is skipped. The default lists this laptop's GPU (Ollama) and a RunPod endpoint; remove one to use only the other. Without a `Servers` list, the single `Ollama` section is used.

1. Install Ollama and run `ollama pull qwen2.5:7b`.
2. Run the sorter once (the step reads `data/output/cedict.sqlite` and `data/input/frequency/essay.txt`).
3. Pilot, the 300 most common words:

```bash
dotnet run --project "AI Glosses"
```

   Check `data/ai/review.tsv` (opens in Excel): CC-CEDICT's first meaning, the hand-picked short form, and the AI's pick side by side.
4. Full run (resumes; answered words are skipped, so it can be stopped with Ctrl+C and started again):

```bash
dotnet run --project "AI Glosses" -- --limit 20000
```

5. Run the sorter again: it reads `data/ai/ai_glosses.sqlite` (`AiGlosses` in `appsettings.json`) and uses the AI's meaning and short form for words that are **not** in `common-glosses.tsv` (the hand-picked list always wins).

Settings (model, batch size, word count) are in `AI Glosses/appsettings.json`. `data/ai/` is not in git.

## License

### This project (tool source code)

This repository’s **source code** is under the [MIT License](LICENSE).

### CC-CEDICT data (important)

CC-CEDICT is **not** included in this repo. When you download and use it:

- License: [Creative Commons Attribution-ShareAlike 4.0](https://creativecommons.org/licenses/by-sa/4.0/)
- **Attribution:** credit [CC-CEDICT / MDBG](https://www.mdbg.net/chinese/dictionary?page=cc-cedict) in your app (e.g. About screen)
- **ShareAlike:** if you distribute the **generated** `cedict.sqlite` (a derivative of CC-CEDICT), you may need to allow others to use and share it under the same license — confirm with the [CC-CEDICT wiki](https://cc-cedict.org/wiki/) and your legal needs

This tool only processes data you supply locally; it does not redistribute CC-CEDICT.

### Other data and libraries

| What | Used by | Licence | In this repo? |
|------|---------|---------|---------------|
| [Tatoeba](https://tatoeba.org) sentences | `Example Sentences` | CC BY 2.0 FR (credit each sentence's author; see [Tatoeba licence](#tatoeba-licence)) | No, you download it |
| [OpenCC](https://github.com/BYVoid/OpenCC) dictionaries | `Example Sentences` | Apache-2.0 (`Example Sentences/OpenCC/LICENSE`) | Yes |
| [jieba](https://github.com/fxsjy/jieba) word list `dict.txt.big` | `Example Sentences` (via `Chinese Text`) | MIT; only read at build time | No, you download it |
| [rime-essay](https://github.com/rime/rime-essay) `essay.txt` | main project (optional), `AI Glosses`, `Example Sentences` | LGPL-3.0; only read at build time | No, you download it |
| [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | `Example Sentences` | MIT | No, NuGet package |
| Microsoft.Data.Sqlite, Microsoft.Extensions.Configuration | all projects | MIT | No, NuGet packages |
| [Qwen2.5](https://github.com/QwenLM/Qwen2.5) model (or the model you choose) | `AI Glosses` | Apache-2.0 for Qwen2.5 7B; check your model's licence | No, run locally |

The AI only **chooses** among CC-CEDICT's own meanings and writes 1–3 word short forms; its answers stay in `data/ai/`, which is not in git.
