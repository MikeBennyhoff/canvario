// THE ONE FILE TO CHANGE to use your own database.
// As shipped, runQuery is null and the starter draws the report from the repository's invented demo data.
// To use your database: export a function that runs the SQL Canvario writes and returns the rows, for example with PostgreSQL:
//
//   import pg from 'pg';
//   const pool = new pg.Pool({ connectionString: process.env.DATABASE_URL });
//   export const runQuery = async (sql) => (await pool.query(sql)).rows;
//
// Your connection lives here and nowhere else. Rules for the rows: an array of objects, column name -> value;
// a value is text, a number or null. Then set `dialect` in lib/report.js to match your database.
export const runQuery = null;
