export type Dialect = 'sqlserver' | 'postgres' | 'sqlite' | 'duckdb' | 'mysql';
export type Recipe = string | object;
export interface Options { dialect?: Dialect; canvasctl?: string }
export interface Query { id: string; sql: string }
export type Rows = Record<string, Array<Record<string, string | number | boolean | null>>>;
export class CanvasctlError extends Error { code: number }
export function plan(recipe: Recipe, opts?: Options & { rows?: Rows }): Promise<{ complete: boolean; queries: Query[]; warnings: string[] }>;
export function draw(recipe: Recipe, rows: Rows, opts?: Options): Promise<{ complete: true; html: string } | { complete: false; queries: Query[]; warnings: string[] }>;
export function render(recipe: Recipe, runQuery: (sql: string) => Promise<Array<Record<string, unknown>>>, opts?: Options): Promise<string>;
export const DIALECTS: Dialect[];
