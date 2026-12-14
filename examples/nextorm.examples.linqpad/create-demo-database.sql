-- Nextorm LINQPad demo database: authors and their books.
-- Recreate nextorm-demo.db from scratch with any SQLite client, for example:
--   sqlite3 nextorm-demo.db < create-demo-database.sql
-- The shipped nextorm-demo.db file contains exactly this schema and data.

CREATE TABLE authors (
    id   INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);

CREATE TABLE books (
    id        INTEGER PRIMARY KEY,
    title     TEXT NOT NULL,
    author_id INTEGER NOT NULL REFERENCES authors (id),
    year      INTEGER NULL
);

INSERT INTO authors (id, name) VALUES
    (1, 'Ada'),
    (2, 'Alan'),
    (3, 'Grace');

INSERT INTO books (id, title, author_id, year) VALUES
    (1, 'Notes',     1, 1843),
    (2, 'Sketch',    1, 1842),
    (3, 'Machines',  2, 1936),
    (4, 'Compilers', 3, NULL);
