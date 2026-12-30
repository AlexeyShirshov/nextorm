-- New in-memory SQLite database only
CREATE TABLE customers(id INTEGER PRIMARY KEY, name TEXT NOT NULL);
CREATE TABLE orders(id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL, status TEXT NOT NULL, total_cents INTEGER NOT NULL);
INSERT INTO customers VALUES (1,'Amina'),(2,'Malika'),(3,'Alex');
WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<18)
INSERT INTO orders SELECT i, CASE WHEN i IN (1,3) THEN 1 ELSE 2 END,
CASE WHEN i IN (1,3) THEN 'Paid' WHEN i=18 THEN 'Refunded' ELSE 'Pending' END, i*100 FROM n;
