-- AR Arena FPS: Supabase schema. Paste into Supabase > SQL Editor > Run.
-- Tables are locked (RLS on, no policies, no grants). Clients may ONLY call the RPC functions below,
-- and every function re-validates the player's secret token. The server is the authority on HP, ammo, fire rate.
create extension if not exists pgcrypto;

create table if not exists public.rooms (
  id text primary key,
  status text not null default 'lobby' check (status in ('lobby','active','finished')),
  max_hp int not null default 300,
  damage int not null default 50,
  mag_size int not null default 12,
  fire_interval_ms int not null default 250,
  reload_ms int not null default 1800,
  winner uuid,
  end_reason text,
  created_at timestamptz not null default now(),
  started_at timestamptz,
  ended_at timestamptz
);

create table if not exists public.players (
  id uuid primary key default gen_random_uuid(),
  room_id text not null references public.rooms(id) on delete cascade,
  seat int not null check (seat in (1,2)),
  name text not null,
  token uuid not null default gen_random_uuid(),
  hp int not null default 300,
  ammo int not null default 12,
  hits int not null default 0,
  shots int not null default 0,
  consented boolean not null default false,
  ready boolean not null default false,
  last_seen timestamptz not null default now(),
  last_shot_at timestamptz not null default 'epoch',
  last_seq int not null default 0,
  reloading_until timestamptz,
  unique (room_id, seat)
);

alter table public.rooms enable row level security;
alter table public.players enable row level security;
revoke all on public.rooms, public.players from anon, authenticated, public;

create or replace function public._auth(p_player uuid, p_token uuid) returns public.players
language plpgsql security definer set search_path = public as $$
declare v public.players;
begin
  select * into v from public.players where id = p_player and token = p_token;
  if not found then raise exception 'unauthorized'; end if;
  return v;
end $$;

create or replace function public._state(p_room text) returns jsonb
language sql security definer set search_path = public as $$
  select jsonb_build_object(
    'room', jsonb_build_object('id', r.id, 'status', r.status, 'max_hp', r.max_hp, 'damage', r.damage,
            'mag_size', r.mag_size, 'fire_interval_ms', r.fire_interval_ms, 'reload_ms', r.reload_ms,
            'winner', r.winner, 'end_reason', r.end_reason),
    'players', coalesce((select jsonb_agg(jsonb_build_object(
            'id', p.id, 'seat', p.seat, 'name', p.name, 'hp', p.hp, 'ammo', p.ammo,
            'consented', p.consented, 'ready', p.ready,
            'reloading', (p.reloading_until is not null and p.reloading_until > now()),
            'connected', (p.last_seen > now() - interval '15 seconds'),
            'hits', p.hits, 'shots', p.shots) order by p.seat)
            from public.players p where p.room_id = r.id), '[]'::jsonb),
    'server_ms', (extract(epoch from clock_timestamp()) * 1000)::bigint)
  from public.rooms r where r.id = p_room;
$$;

create or replace function public.create_room(p_name text) returns jsonb
language plpgsql security definer set search_path = public as $$
declare code text; alphabet text := 'ABCDEFGHJKMNPQRSTUVWXYZ23456789'; i int; pid uuid; tok uuid; r public.rooms;
begin
  delete from public.rooms where created_at < now() - interval '1 day';
  loop
    code := '';
    for i in 1..6 loop
      code := code || substr(alphabet, 1 + floor(random() * length(alphabet))::int, 1);
    end loop;
    exit when not exists (select 1 from public.rooms where id = code);
  end loop;
  insert into public.rooms(id) values (code) returning * into r;
  insert into public.players(room_id, seat, name, hp, ammo)
    values (code, 1, left(coalesce(nullif(trim(p_name), ''), 'Player 1'), 20), r.max_hp, r.mag_size)
    returning id, token into pid, tok;
  return jsonb_build_object('room_id', code, 'player_id', pid, 'token', tok);
end $$;

create or replace function public.join_room(p_room text, p_name text) returns jsonb
language plpgsql security definer set search_path = public as $$
declare r public.rooms; free_seat int; pid uuid; tok uuid;
begin
  select * into r from public.rooms where id = upper(trim(p_room)) for update;
  if not found then raise exception 'room_not_found'; end if;
  if r.status <> 'lobby' then raise exception 'room_not_joinable'; end if;
  select s into free_seat from generate_series(1, 2) s
    where not exists (select 1 from public.players where room_id = r.id and seat = s) order by s limit 1;
  if free_seat is null then raise exception 'room_full'; end if;
  insert into public.players(room_id, seat, name, hp, ammo)
    values (r.id, free_seat, left(coalesce(nullif(trim(p_name), ''), 'Player ' || free_seat), 20), r.max_hp, r.mag_size)
    returning id, token into pid, tok;
  return jsonb_build_object('room_id', r.id, 'player_id', pid, 'token', tok);
end $$;

create or replace function public.get_state(p_player uuid, p_token uuid) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms; opp public.players;
begin
  me := public._auth(p_player, p_token);
  update public.players set last_seen = now() where id = me.id;
  select * into r from public.rooms where id = me.room_id for update;
  update public.players p set ammo = r.mag_size, reloading_until = null
    where p.room_id = r.id and p.reloading_until is not null and p.reloading_until <= now();
  if r.status = 'active' then
    select * into opp from public.players where room_id = r.id and id <> me.id;
    if found and opp.last_seen < now() - interval '45 seconds' then
      update public.rooms set status = 'finished', winner = me.id, end_reason = 'opponent_timeout', ended_at = now() where id = r.id;
    end if;
  end if;
  return public._state(me.room_id);
end $$;

create or replace function public.set_consent(p_player uuid, p_token uuid, p_value boolean) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  if r.status = 'lobby' then
    update public.players set consented = p_value, ready = case when p_value then ready else false end where id = me.id;
  end if;
  return public._state(r.id);
end $$;

create or replace function public.set_ready(p_player uuid, p_token uuid, p_value boolean) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  if r.status <> 'lobby' then return public._state(r.id); end if;
  if p_value and (select count(*) from public.players where room_id = r.id and consented) < 2 then
    raise exception 'consent_required';
  end if;
  update public.players set ready = p_value where id = me.id;
  if (select count(*) from public.players where room_id = r.id and ready) = 2 then
    update public.players set hp = r.max_hp, ammo = r.mag_size, hits = 0, shots = 0, reloading_until = null,
      last_seq = 0, last_shot_at = 'epoch' where room_id = r.id;
    update public.rooms set status = 'active', started_at = now(), winner = null, end_reason = null where id = r.id;
  end if;
  return public._state(r.id);
end $$;

-- Authoritative shot validation. The client reports what its vision pipeline saw; the server checks
-- that the shot is physically plausible (ammo, fire rate, replay, reload) and that the claimed track
-- meets confidence / stability / identity thresholds, and that the target consented.
create or replace function public.fire(p_player uuid, p_token uuid, p_seq int, p_hit boolean,
                                       p_conf real, p_track_ms int, p_sig real, p_aim real) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; opp public.players; r public.rooms;
        applied boolean := false; reason text := 'miss'; new_hp int := null; rej text := null;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  update public.players p set ammo = r.mag_size, reloading_until = null
    where p.room_id = r.id and p.reloading_until is not null and p.reloading_until <= now();
  select * into me from public.players where id = me.id;
  update public.players set last_seen = now() where id = me.id;

  if r.status <> 'active' then rej := 'not_active';
  elsif me.hp <= 0 then rej := 'dead';
  elsif p_seq <= me.last_seq then rej := 'replay';
  elsif me.reloading_until is not null then rej := 'reloading';
  elsif me.ammo <= 0 then rej := 'empty';
  elsif now() - me.last_shot_at < make_interval(secs => r.fire_interval_ms / 1000.0) then rej := 'rate_limited';
  end if;
  if rej is not null then
    return jsonb_build_object('ok', false, 'applied', false, 'reason', rej, 'state', public._state(r.id));
  end if;

  update public.players set ammo = ammo - 1, shots = shots + 1, last_seq = p_seq, last_shot_at = now() where id = me.id;
  select * into opp from public.players where room_id = r.id and id <> me.id for update;

  if p_hit then
    if opp.id is null or opp.hp <= 0 then reason := 'target_dead';
    elsif not opp.consented then reason := 'target_not_registered';
    elsif p_conf < 0.45 then reason := 'low_confidence';
    elsif p_track_ms < 400 then reason := 'unstable_track';
    elsif p_sig < 0.6 then reason := 'identity_mismatch';
    elsif p_aim > 1.0 then reason := 'off_target';
    else
      applied := true; reason := 'hit';
      update public.players set hp = greatest(hp - r.damage, 0) where id = opp.id returning hp into new_hp;
      update public.players set hits = hits + 1 where id = me.id;
      if new_hp = 0 then
        update public.rooms set status = 'finished', winner = me.id, end_reason = 'elimination', ended_at = now() where id = r.id;
      end if;
    end if;
  end if;
  return jsonb_build_object('ok', true, 'applied', applied, 'reason', reason,
    'damage', case when applied then r.damage else 0 end, 'target_hp', coalesce(new_hp, opp.hp),
    'state', public._state(r.id));
end $$;

create or replace function public.reload(p_player uuid, p_token uuid) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  update public.players p set ammo = r.mag_size, reloading_until = null
    where p.room_id = r.id and p.reloading_until is not null and p.reloading_until <= now();
  select * into me from public.players where id = me.id;
  if r.status = 'active' and me.hp > 0 and me.reloading_until is null and me.ammo < r.mag_size then
    update public.players set reloading_until = now() + make_interval(secs => r.reload_ms / 1000.0) where id = me.id;
  end if;
  return public._state(r.id);
end $$;

create or replace function public.leave_room(p_player uuid, p_token uuid) returns void
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  if r.status = 'active' then
    update public.rooms set status = 'finished', end_reason = 'forfeit', ended_at = now(),
      winner = (select id from public.players where room_id = r.id and id <> me.id) where id = r.id;
  else
    delete from public.players where id = me.id;
    if not exists (select 1 from public.players where room_id = r.id) then
      delete from public.rooms where id = r.id;
    else
      update public.players set ready = false where room_id = r.id;
    end if;
  end if;
end $$;

create or replace function public.rematch(p_player uuid, p_token uuid) returns jsonb
language plpgsql security definer set search_path = public as $$
declare me public.players; r public.rooms;
begin
  me := public._auth(p_player, p_token);
  select * into r from public.rooms where id = me.room_id for update;
  if r.status = 'finished' then
    update public.rooms set status = 'lobby', winner = null, end_reason = null, started_at = null, ended_at = null where id = r.id;
    update public.players set hp = r.max_hp, ammo = r.mag_size, hits = 0, shots = 0, consented = false, ready = false,
      reloading_until = null, last_seq = 0 where room_id = r.id;
  end if;
  return public._state(r.id);
end $$;

revoke execute on function public._auth(uuid, uuid), public._state(text) from public, anon, authenticated;
grant execute on function
  public.create_room(text), public.join_room(text, text), public.get_state(uuid, uuid),
  public.set_consent(uuid, uuid, boolean), public.set_ready(uuid, uuid, boolean),
  public.fire(uuid, uuid, int, boolean, real, int, real, real), public.reload(uuid, uuid),
  public.leave_room(uuid, uuid), public.rematch(uuid, uuid)
  to anon, authenticated;
