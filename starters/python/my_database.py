"""THE ONE FILE TO CHANGE to use your own database.

Canvario writes SQL; run_query runs it and returns the rows. Your connection lives here and nowhere else.
As shipped it reads the repository's invented demo data (a CSV file) in memory, with DuckDB: no database to install
and no file to create.

Rules for the rows: a list with one dictionary per row, column name -> value, and every value text or None.

To use your database, replace everything below with your own driver and set DIALECT to match
(postgres, sqlserver, mysql or sqlite). For example, with PostgreSQL:

    import psycopg
    DIALECT = "postgres"

    def run_query(sql):
        with psycopg.connect(os.environ["DATABASE_URL"]) as conn, conn.cursor() as cur:
            cur.execute(sql)
            names = [column[0] for column in cur.description]
            return [{n: None if v is None else str(v) for n, v in zip(names, row)} for row in cur.fetchall()]
"""
import os

import duckdb

DIALECT = "duckdb"

_csv = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "examples", "data", "salesforce", "Opportunity.csv")
_demo = duckdb.connect(":memory:")
_demo.execute("CREATE SCHEMA salesforce")
_demo.execute("CREATE TABLE salesforce.Opportunity AS SELECT * FROM read_csv_auto('" + _csv.replace("\\", "/").replace("'", "''") + "')")


def run_query(sql):
    cur = _demo.cursor()  # one cursor per query, so two page requests do not share one
    try:
        cur.execute(sql)
        names = [column[0] for column in cur.description]
        return [{n: None if v is None else str(v) for n, v in zip(names, row)} for row in cur.fetchall()]
    finally:
        cur.close()
