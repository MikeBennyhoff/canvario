// THE ONE FILE TO CHANGE to use your own database.
// Canvario writes SQL; runQuery runs it and returns the rows. Your connection lives here and nowhere else.
// As shipped it reads the repository's invented demo data (a CSV file) in memory, with DuckDB: no database to
// install and no file to create.
//
// Rules for the rows: an array with one object per row, column name -> value; a value is text, a number or null.
//
// To use your database, replace everything below with your own driver and set `dialect` to match
// (postgres, sqlserver, mysql or sqlite). For example, with PostgreSQL:
//
//   import pg from 'pg';
//   const pool = new pg.Pool({ connectionString: process.env.DATABASE_URL });
//   export const dialect = 'postgres';
//   export const runQuery = async (sql) => (await pool.query(sql)).rows;
import { fileURLToPath } from 'node:url';
import { DuckDBInstance } from '@duckdb/node-api';

export const dialect = 'duckdb';

const csv = fileURLToPath(new URL('../../examples/data/salesforce/Opportunity.csv', import.meta.url))
  .replaceAll('\\', '/')
  .replaceAll("'", "''");
const instance = await DuckDBInstance.create(':memory:');
const setup = await instance.connect();
await setup.run('CREATE SCHEMA salesforce');
await setup.run(`CREATE TABLE salesforce.Opportunity AS SELECT * FROM read_csv_auto('${csv}')`);
setup.closeSync();

export async function runQuery(sql) {
  const connection = await instance.connect(); // one connection per query, so two page requests do not share one
  try {
    return (await connection.runAndReadAll(sql)).getRowObjectsJson(); // big numbers and dates arrive as text
  } finally {
    connection.closeSync();
  }
}
