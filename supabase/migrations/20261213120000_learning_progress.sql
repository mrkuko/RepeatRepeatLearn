-- Learning progress synced between a learner's devices (RepeatRepeatLearn, Phase 5).
--
-- Run once in the Supabase dashboard: SQL Editor → paste this file → Run. It is safe to run again.
--
-- Rules:
-- * Every row belongs to one user (user_id). Row-level security lets a signed-in user see and change only their own
--   rows; anonymous visitors see nothing. Rows disappear with the account (on delete cascade).
-- * updated_at is when the progress changed on the device. A write with an older updated_at than the stored row is
--   ignored, so a device that was offline cannot overwrite newer progress from another device ("last writer wins").
-- * synced_at is set by the server on every accepted write. Devices download only rows with a newer synced_at than the
--   newest they have seen, so device clocks do not matter for what is downloaded.

-- ---- Tables -------------------------------------------------------------------------------------

create table if not exists public.question_progress (
    user_id       uuid        not null default auth.uid() references auth.users (id) on delete cascade,
    key           text        not null check (char_length(key) between 1 and 600), -- "file#id", e.g. "analytic-math/01-basics/quiz.yaml#I-01"
    seen          integer     not null default 0 check (seen >= 0),
    right_count   integer     not null default 0 check (right_count >= 0),
    wrong_count   integer     not null default 0 check (wrong_count >= 0),
    box           smallint    not null default 0 check (box between 0 and 5), -- Leitner box; 0 = not answered (or reset)
    due           date,
    last_answered timestamptz,
    updated_at    timestamptz not null,
    synced_at     timestamptz not null default now(),
    primary key (user_id, key)
);

create table if not exists public.topic_progress (
    user_id    uuid        not null default auth.uid() references auth.users (id) on delete cascade,
    key        text        not null check (char_length(key) between 1 and 600), -- "subjectId/topicId"
    notes_read boolean     not null default false,
    updated_at timestamptz not null,
    synced_at  timestamptz not null default now(),
    primary key (user_id, key)
);

create index if not exists question_progress_user_synced on public.question_progress (user_id, synced_at);
create index if not exists topic_progress_user_synced on public.topic_progress (user_id, synced_at);

-- ---- Newer wins, and the server stamps synced_at ------------------------------------------------

create or replace function public.progress_before_write()
returns trigger
language plpgsql
set search_path = ''
as $$
begin
    -- An update that is not newer than what is stored is dropped (returning null skips this row).
    if tg_op = 'UPDATE' and new.updated_at <= old.updated_at then
        return null;
    end if;
    new.synced_at := now();
    return new;
end;
$$;

drop trigger if exists question_progress_before_write on public.question_progress;
create trigger question_progress_before_write
    before insert or update on public.question_progress
    for each row execute function public.progress_before_write();

drop trigger if exists topic_progress_before_write on public.topic_progress;
create trigger topic_progress_before_write
    before insert or update on public.topic_progress
    for each row execute function public.progress_before_write();

-- ---- Who may do what ----------------------------------------------------------------------------

alter table public.question_progress enable row level security;
alter table public.topic_progress enable row level security;

revoke all on table public.question_progress from anon;
revoke all on table public.topic_progress from anon;
grant select, insert, update, delete on table public.question_progress to authenticated;
grant select, insert, update, delete on table public.topic_progress to authenticated;

drop policy if exists "Own question progress" on public.question_progress;
create policy "Own question progress" on public.question_progress
    for all to authenticated
    using (user_id = (select auth.uid()))
    with check (user_id = (select auth.uid()));

drop policy if exists "Own topic progress" on public.topic_progress;
create policy "Own topic progress" on public.topic_progress
    for all to authenticated
    using (user_id = (select auth.uid()))
    with check (user_id = (select auth.uid()));
