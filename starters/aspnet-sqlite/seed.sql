-- Invented sample data. The starter creates sample.db from this file the first time it runs.
CREATE TABLE sales (
    Id      INTEGER PRIMARY KEY,
    Region  TEXT NOT NULL,
    Product TEXT NOT NULL,
    Month   TEXT NOT NULL,   -- yyyy-MM
    Amount  REAL NOT NULL
);

INSERT INTO sales (Region, Product, Month, Amount) VALUES
 ('East',  'Widget',  '2026-01', 1200), ('East',  'Gadget',  '2026-01',  800), ('West',  'Widget',  '2026-01', 1500), ('West',  'Gadget',  '2026-01',  400),
 ('North', 'Widget',  '2026-01',  600), ('South', 'Gadget',  '2026-01',  950),
 ('East',  'Widget',  '2026-02', 1350), ('East',  'Gadget',  '2026-02',  900), ('West',  'Widget',  '2026-02', 1650), ('West',  'Gadget',  '2026-02',  520),
 ('North', 'Widget',  '2026-02',  710), ('South', 'Gadget',  '2026-02', 1020),
 ('East',  'Widget',  '2026-03', 1480), ('East',  'Gadget',  '2026-03', 1010), ('West',  'Widget',  '2026-03', 1720), ('West',  'Gadget',  '2026-03',  610),
 ('North', 'Widget',  '2026-03',  800), ('South', 'Gadget',  '2026-03', 1100),
 ('East',  'Gizmo',   '2026-03',  300), ('West',  'Gizmo',   '2026-03',  450), ('North', 'Gizmo',   '2026-03',  150), ('South', 'Gizmo',   '2026-03',  250);
