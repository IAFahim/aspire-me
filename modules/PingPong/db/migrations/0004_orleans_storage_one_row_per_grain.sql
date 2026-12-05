-- One row per grain in OrleansStorage.
--
-- The stock Orleans schema (0003) gives OrleansStorage only a non-unique index, and WriteToStorage()
-- writes a grain's first state with INSERT ... WHERE NOT EXISTS. Under READ COMMITTED two first writes
-- that overlap (a duplicate activation during a membership change, say) both see "not exists", both
-- insert, and both are told they wrote version 1. Reads then pick one of the two rows, so the other
-- write is lost without any error.
--
-- With this unique index the second insert waits for the first to commit and then fails with a unique
-- violation, which Orleans surfaces as a failed WriteStateAsync: the caller sees an error instead of
-- losing data. 0003 is left as shipped by Orleans; this file only adds the constraint.
--
-- NULLS NOT DISTINCT needs Postgres 15 or later: GrainIdExtensionString is NULL for most grains and
-- must still count as "the same key".

DO $$
DECLARE
    duplicated_grains bigint;
BEGIN
    SELECT count(*) INTO duplicated_grains
    FROM (
        SELECT 1
        FROM OrleansStorage
        GROUP BY ServiceId, GrainTypeHash, GrainIdHash, GrainIdN0, GrainIdN1, GrainTypeString, GrainIdExtensionString
        HAVING count(*) > 1
    ) AS duplicates;

    IF duplicated_grains > 0 THEN
        RAISE EXCEPTION
            'OrleansStorage has % grain(s) with more than one row, left by the first-write race this migration closes. '
            'Keep the row each grain should have (usually the newest ModifiedOn), delete the others, then run migrate again.',
            duplicated_grains;
    END IF;
END
$$;

CREATE UNIQUE INDEX ux_orleansstorage_grain
    ON OrleansStorage (ServiceId, GrainTypeHash, GrainIdHash, GrainIdN0, GrainIdN1, GrainTypeString, GrainIdExtensionString)
    NULLS NOT DISTINCT;
