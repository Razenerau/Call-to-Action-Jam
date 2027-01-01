-- AI Takeover: the online save (save codes and optional email recovery), for a Supabase project.
-- Run it once in the Supabase SQL Editor. Running it again is safe: it keeps every save and only refreshes the rules.
--
-- How it's protected. The game is a public web page, so its publishable key is public too, and nothing here relies
-- on that key being secret:
--   * The tables are in the "game_private" schema, which the API doesn't serve. Players can't read, list or change them.
--   * The game can only call the save_* functions below. Each one needs the save's own code, or an email login.
--   * A code has about 10 million million combinations, and one address gets 60 wrong codes an hour.
--   * Never put a secret key (sb_secret_... or service_role) in the game.

create schema if not exists game_private;
revoke all on schema game_private from public, anon, authenticated;

create table if not exists game_private.saves (
  id          uuid primary key default gen_random_uuid(),
  code        text not null unique,            -- as the player sees it: PIGEON-K4X7-M9QT
  code_key    text not null unique,            -- the same without dashes, to look it up
  data        text not null check (octet_length(data) <= 60000),
  summary     text not null default '{}' check (octet_length(summary) <= 500),   -- what the game shows when asking which save to keep
  revision    integer not null default 1,      -- goes up with every save, so an old copy can't replace a newer one
  writer      text not null default '',        -- the browser that saved last (a random id)
  user_id     uuid references auth.users (id) on delete set null,   -- the email login, if the player added one
  created_at  timestamptz not null default now(),
  updated_at  timestamptz not null default now()
);
create index if not exists saves_user_id on game_private.saves (user_id) where user_id is not null;

-- Wrong codes and new saves per internet address and hour. Addresses are kept scrambled, for two days at most.
create table if not exists game_private.attempts (
  address  text not null,
  kind     text not null,
  hour     timestamptz not null,
  n        integer not null default 0,
  primary key (address, kind, hour)
);
create table if not exists game_private.salt (
  only_row boolean primary key default true check (only_row),
  value    text not null default gen_random_uuid()::text || gen_random_uuid()::text
);
insert into game_private.salt default values on conflict do nothing;

-- A second lock: with row level security on and no rules, only the functions below get through.
alter table game_private.saves enable row level security;
alter table game_private.attempts enable row level security;
alter table game_private.salt enable row level security;
revoke all on all tables in schema game_private from public, anon, authenticated;

-- ---------------------------------------------------------------- helpers (the API can't call these)

-- Who is calling, scrambled. Home internet hands out whole IPv6 blocks, so a /64 counts as one address.
create or replace function game_private.caller() returns text
language plpgsql stable set search_path = '' as $$
declare
  headers json := nullif(current_setting('request.headers', true), '')::json;
  raw text := trim(coalesce(headers ->> 'cf-connecting-ip', split_part(headers ->> 'x-forwarded-for', ',', 1), ''));
  ip inet;
begin
  begin
    ip := raw::inet;
    if family(ip) = 6 then ip := network(set_masklen(ip, 64)); end if;
    raw := ip::text;
  exception when others then
    raw := 'unknown';
  end;
  return encode(sha256(convert_to(raw || (select value from game_private.salt), 'UTF8')), 'hex');
end $$;

create or replace function game_private.used(p_kind text, p_hours integer) returns integer
language sql stable set search_path = '' as $$
  select coalesce(sum(n), 0)::integer from game_private.attempts
  where address = game_private.caller() and kind = p_kind
    and hour > date_trunc('hour', now()) - make_interval(hours => p_hours)
$$;

create or replace function game_private.count_one(p_kind text) returns void
language plpgsql set search_path = '' as $$
begin
  insert into game_private.attempts (address, kind, hour, n)
  values (game_private.caller(), p_kind, date_trunc('hour', now()), 1)
  on conflict (address, kind, hour) do update set n = game_private.attempts.n + 1;
  if random() < 0.02 then
    delete from game_private.attempts where hour < now() - interval '2 days';
  end if;
end $$;

-- What a player typed, made comparable: no dashes or spaces, and look-alikes in the last 8 characters fixed
-- (codes never use 0 1 2 5 6 8 or vowels).
create or replace function game_private.code_key(p_code text) returns text
language sql immutable set search_path = '' as $$
  select case when length(c) between 11 and 20
    then left(c, length(c) - 8) || translate(right(c, 8), '12568I', 'LZSGBL') else '' end
  from (select regexp_replace(upper(left(coalesce(p_code, ''), 60)), '[^A-Z0-9]', '', 'g') as c) t
$$;

create or replace function game_private.new_code() returns text
language plpgsql volatile set search_path = '' as $$
declare
  words constant text[] := array[
    'PIGEON','ROBOT','SERVER','PIXEL','DRONE','CLOUD','LASER','ROCKET','TURBO','COSMIC','NEON','MATRIX','BINARY','CIPHER','SIGNAL','VECTOR',
    'QUANTUM','PHOTON','GALAXY','COMET','ORBIT','METEOR','SATURN','NEBULA','MAGNET','CIRCUIT','BATTERY','ANTENNA','CAPTCHA','KEYBOARD','MONITOR','ROUTER',
    'FEATHER','BREADCRUMB','SIDEWALK','SUBWAY','BROOKLYN','QUEENS','HARLEM','ASTORIA','SKYLINE','TAXICAB','BAGEL','PRETZEL','WAFFLE','NOODLE','PICKLE','MUFFIN',
    'TIGER','PANDA','FALCON','OTTER','WALRUS','BADGER','LIZARD','DOLPHIN','THUNDER','VOLCANO','GLACIER','CACTUS','MAPLE','AMBER','COBALT','VIOLET'];
  letters constant text := 'BCDFGHJKLMNPQRSTVWXYZ3479';   -- 25: no vowels (no accidental words), no look-alikes
  -- Two random uuids hold 244 truly random bits. The fixed bits are in bytes 6 and 8, which are skipped.
  b bytea := uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid());
  tail text := '';
  i integer;
  at integer;
begin
  for i in 0..7 loop
    at := case when i < 3 then i * 2 when i < 6 then 10 + (i - 3) * 2 else 16 + (i - 6) * 2 end;
    tail := tail || substr(letters, 1 + (get_byte(b, at) * 256 + get_byte(b, at + 1)) % 25, 1);
  end loop;
  return words[1 + get_byte(b, 28) % 64] || '-' || left(tail, 4) || '-' || right(tail, 4);
end $$;

-- ---------------------------------------------------------------- what the game can call

-- A new online save. Returns its code.
create or replace function public.save_create(p_data text, p_summary text, p_writer text) returns json
language plpgsql volatile security definer set search_path = '' as $$
declare
  c text;
begin
  if p_data is null or octet_length(p_data) not between 2 and 60000 or octet_length(coalesce(p_summary, '')) > 500 then
    return json_build_object('ok', false, 'error', 'bad_data');
  end if;
  if game_private.used('create', 1) >= 30 or game_private.used('create', 24) >= 100 then
    return json_build_object('ok', false, 'error', 'slow_down');
  end if;
  perform game_private.count_one('create');
  for i in 1..5 loop
    c := game_private.new_code();
    begin
      insert into game_private.saves (code, code_key, data, summary, writer)
      values (c, game_private.code_key(c), p_data, coalesce(p_summary, '{}'), left(coalesce(p_writer, ''), 64));
      return json_build_object('ok', true, 'code', c, 'revision', 1);
    exception when unique_violation then null;   -- that code exists: another one
    end;
  end loop;
  return json_build_object('ok', false, 'error', 'try_again');
end $$;

-- Saves over the online save, only if this browser had its latest version (or wrote that version itself).
create or replace function public.save_put(p_code text, p_revision integer, p_data text, p_summary text, p_writer text) returns json
language plpgsql volatile security definer set search_path = '' as $$
declare
  s record;
  w text := left(coalesce(p_writer, ''), 64);
begin
  if p_data is null or octet_length(p_data) not between 2 and 60000 or octet_length(coalesce(p_summary, '')) > 500 then
    return json_build_object('ok', false, 'error', 'bad_data');
  end if;
  if game_private.used('wrong', 1) >= 60 then return json_build_object('ok', false, 'error', 'slow_down'); end if;
  select id, revision, summary, writer, user_id into s from game_private.saves
    where code_key = game_private.code_key(p_code) for update;
  if not found then
    perform game_private.count_one('wrong');
    return json_build_object('ok', false, 'error', 'not_found');
  end if;
  if s.revision is distinct from p_revision and (w = '' or s.writer <> w) then
    return json_build_object('ok', false, 'error', 'newer', 'revision', s.revision, 'summary', s.summary,
                             'has_email', s.user_id is not null);
  end if;
  update game_private.saves set data = p_data, summary = coalesce(p_summary, '{}'), writer = w,
    revision = s.revision + 1, updated_at = now() where id = s.id;
  return json_build_object('ok', true, 'revision', s.revision + 1, 'has_email', s.user_id is not null);
end $$;

-- The progress behind a code.
create or replace function public.save_get(p_code text) returns json
language plpgsql volatile security definer set search_path = '' as $$
declare
  s record;
begin
  if game_private.used('wrong', 1) >= 60 then return json_build_object('ok', false, 'error', 'slow_down'); end if;
  select * into s from game_private.saves where code_key = game_private.code_key(p_code);
  if not found then
    perform game_private.count_one('wrong');
    return json_build_object('ok', false, 'error', 'not_found');
  end if;
  return json_build_object('ok', true, 'code', s.code, 'revision', s.revision, 'data', s.data, 'summary', s.summary,
                           'has_email', s.user_id is not null);
end $$;

-- Adds the email the player has just logged in with to their save. A save that has one keeps it, so somebody who
-- saw the code can't take the recovery over.
create or replace function public.save_link_email(p_code text) returns json
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := auth.uid();
  s record;
begin
  if me is null then return json_build_object('ok', false, 'error', 'login'); end if;
  if game_private.used('wrong', 1) >= 60 then return json_build_object('ok', false, 'error', 'slow_down'); end if;
  select id, user_id into s from game_private.saves where code_key = game_private.code_key(p_code) for update;
  if not found then
    perform game_private.count_one('wrong');
    return json_build_object('ok', false, 'error', 'not_found');
  end if;
  if s.user_id is not null and s.user_id <> me then return json_build_object('ok', false, 'error', 'other_email'); end if;
  update game_private.saves set user_id = me where id = s.id;
  return json_build_object('ok', true);
end $$;

-- The saves of the email the player has just logged in with: the three played last.
create or replace function public.save_list_mine() returns json
language sql stable security definer set search_path = '' as $$
  select json_build_object('ok', auth.uid() is not null, 'saves', coalesce((
    select json_agg(json_build_object('code', t.code, 'summary', t.summary) order by t.updated_at desc)
    from (select code, summary, updated_at from game_private.saves
          where user_id = auth.uid() order by updated_at desc limit 3) t), '[]'::json))
$$;

revoke all on all functions in schema game_private from public, anon, authenticated;
revoke all on function public.save_create(text, text, text), public.save_put(text, integer, text, text, text),
  public.save_get(text), public.save_link_email(text), public.save_list_mine() from public, anon, authenticated;
grant execute on function public.save_create(text, text, text), public.save_put(text, integer, text, text, text),
  public.save_get(text) to anon, authenticated;
grant execute on function public.save_link_email(text), public.save_list_mine() to authenticated;

notify pgrst, 'reload schema';
