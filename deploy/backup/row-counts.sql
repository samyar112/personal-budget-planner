-- Exact row count of every table in schema public, one "table count" line each.
-- Used on the live database and on a restored copy, so the two outputs can be diffed.
SELECT format('%s %s', table_name,
       (xpath('/row/c/text()',
              query_to_xml(format('SELECT count(*) AS c FROM public.%I', table_name), false, true, '')))[1]::text)
FROM information_schema.tables
WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
ORDER BY table_name;
