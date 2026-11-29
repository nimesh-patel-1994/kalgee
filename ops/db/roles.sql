-- Kalgee database login roles (BE-064, SEC-BE-009, TS-021). Run with psql as the database owner; safe to run on every start.
-- Passwords are psql variables (app_password, purge_password), given with -v or by the environment variables KALGEE_APP_PASSWORD and
-- KALGEE_PURGE_PASSWORD. No value is written here. The grants of the roles are an EF Core migration, not part of this script.
-- shortcut(BE-064): the password travels in the ALTER ROLE statement, so a server with log_statement = ddl or all (or a failing
-- ALTER) writes it to its log; upgrade to a pre-hashed SCRAM verifier when hosting is decided (SD-010).
\set ON_ERROR_STOP on

\if :{?app_password}
\else
  \set app_password ''
\endif
\if :{?purge_password}
\else
  \set purge_password ''
\endif
\getenv app_password KALGEE_APP_PASSWORD
\getenv purge_password KALGEE_PURGE_PASSWORD

select :'app_password' = '' as app_password_missing, :'purge_password' = '' as purge_password_missing \gset
\if :app_password_missing
  do $$ begin raise exception 'password for role kalgee_app is not set (KALGEE_APP_PASSWORD)'; end $$;
\endif
\if :purge_password_missing
  do $$ begin raise exception 'password for role kalgee_purge is not set (KALGEE_PURGE_PASSWORD)'; end $$;
\endif

-- One transaction: when the check below fails, no role is created and no LOGIN or password is applied.
begin;

select format('create role %I login', wanted)
from unnest(array['kalgee_app', 'kalgee_purge']) as wanted
where not exists (select 1 from pg_roles where rolname = wanted)
\gexec

alter role kalgee_app with login password :'app_password'; -- secret-scan:ignore (psql variable)
alter role kalgee_purge with login password :'purge_password'; -- secret-scan:ignore (psql variable)

-- A role that already existed with more rights than these two may have is refused, not silently used.
do $$
declare
    unsafe text;
begin
    select string_agg(rolname, ', ' order by rolname) into unsafe
    from pg_roles r
    where rolname in ('kalgee_app', 'kalgee_purge')
      and (rolsuper or rolcreatedb or rolcreaterole or rolbypassrls or rolreplication
           or exists (select 1 from pg_auth_members m where m.member = r.oid));
    if unsafe is not null then
        raise exception 'role % must not be superuser, CREATEDB, CREATEROLE, BYPASSRLS, REPLICATION or a member of any role', unsafe;
    end if;
end
$$;

commit;
