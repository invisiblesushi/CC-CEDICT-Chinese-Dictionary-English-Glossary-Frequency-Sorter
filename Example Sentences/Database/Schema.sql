-- Example sentences from Tatoeba (CC BY 2.0 FR): credit each sentence's author when showing it.
CREATE TABLE sentences (
    id INTEGER PRIMARY KEY,          -- Tatoeba id of the Chinese sentence (https://tatoeba.org/sentences/show/<id>)
    simplified TEXT NOT NULL,
    traditional TEXT NOT NULL,
    english TEXT NOT NULL,
    chinese_author TEXT NOT NULL,
    english_id INTEGER NOT NULL,     -- Tatoeba id of the English translation
    english_author TEXT NOT NULL
);

-- The best example sentences for each word, best first (rank 0). A word is listed under its
-- Simplified and its Traditional form, so either can be looked up.
CREATE TABLE word_examples (
    word TEXT NOT NULL,
    rank INTEGER NOT NULL,
    sentence INTEGER NOT NULL REFERENCES sentences(id),
    PRIMARY KEY (word, rank)
) WITHOUT ROWID;

-- Licence and source details.
CREATE TABLE info (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);
