-- Checks that setup.sql works on a project. It always ends with an error on purpose, so nothing it does is kept:
-- "ALL GOOD" in the error means everything passed.
do $$
declare
  r json; c text; log text := ''; bad integer := 0;
  u uuid := gen_random_uuid();
begin
  perform set_config('request.headers', '{"cf-connecting-ip":"192.0.2.77"}', true);
  insert into auth.users (id, email) values (u, 'online-save-check@example.com');
  set local role anon;
  r := public.save_create('{"a":1}', '{}', 'A'); c := r ->> 'code';
  if not (r ->> 'ok')::boolean then bad := bad + 1; log := log || ' create'; end if;
  if c !~ '^[A-Z]{4,6}[2-9]{1,2}-[A-Z]{4,6}[2-9]{1,2}-[A-Z]{4,6}[2-9]{1,2}$' then bad := bad + 1; log := log || ' code-format'; end if;
  r := public.save_put(c, 1, '{"a":2}', '{}', 'A');
  if (r ->> 'revision')::integer is distinct from 2 then bad := bad + 1; log := log || ' put'; end if;
  r := public.save_put(c, 1, '{"b":1}', '{}', 'B');
  if r ->> 'error' is distinct from 'newer' then bad := bad + 1; log := log || ' newer'; end if;
  r := public.save_get(lower(replace(c, '-', ' ')));
  if r ->> 'data' is distinct from '{"a":2}' then bad := bad + 1; log := log || ' get'; end if;
  if public.save_get('PIGEON7-PIGEON7-PIGEON7') ->> 'error' is distinct from 'not_found' then bad := bad + 1; log := log || ' wrong'; end if;
  begin perform 1 from game_private.saves; bad := bad + 1; log := log || ' anon-can-read-table';
  exception when insufficient_privilege then null; end;
  begin perform public.save_list_mine(); bad := bad + 1; log := log || ' anon-can-list';
  exception when insufficient_privilege then null; end;
  set local role authenticated;
  perform set_config('request.jwt.claims', json_build_object('sub', u)::text, true);
  begin perform 1 from game_private.saves; bad := bad + 1; log := log || ' player-can-read-table';
  exception when insufficient_privilege then null; end;
  if public.save_link_email(c) ->> 'ok' is distinct from 'true' then bad := bad + 1; log := log || ' link'; end if;
  if public.save_list_mine() -> 'saves' -> 0 ->> 'code' is distinct from c then bad := bad + 1; log := log || ' list'; end if;
  reset role;
  raise exception '%', case when bad = 0 then 'ALL GOOD (nothing was kept)' else bad || ' FAILED:' || log end;
end $$;
