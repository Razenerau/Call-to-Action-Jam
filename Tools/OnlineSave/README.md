# Online save: save codes and email recovery

Once Typing Streak II is researched, the game also saves online and gives the player a code such as `PIGEON7-CLOUD42-BAGEL9`.
The code, or an email if they add one, brings their progress back in any browser. There are no passwords.

## Setting up the Supabase project

Done for the "AI Takeover" project on 2027-01-01. Only needed again for a new project.

1. Supabase > SQL Editor: paste `setup.sql` and run it. Running it again is safe and keeps every save.
2. Supabase > Connect: copy the Project URL and the Publishable key (`sb_publishable_...`) into
   `Assets/Resources/OnlineSaveSettings.asset` in Unity. `check.sql` tests the setup and keeps nothing. Never use a secret key: everyone can read what's in a browser game.

## Emails

**Email Recovery** in OnlineSaveSettings is off until this is done. Supabase's own email service only sends to members of
the project's team, 2 an hour, and on the free plan its texts can't be changed to show the code. To turn emails on:

1. Make an account with an email service (Supabase lists Resend, Brevo, Postmark and others).
2. Supabase > Authentication > Emails > SMTP Settings: fill in what that service gives you.
3. Supabase > Authentication > Emails > Templates: in both **Confirm sign up** and **Magic link or OTP**, replace the text with

       <h2>Your AI Takeover code</h2>
       <p>Type this code in the game: <b>{{ .Token }}</b></p>
       <p>If you didn't ask for it, ignore this email.</p>

4. Tick **Email Recovery** in OnlineSaveSettings and make a new build.
5. The limit is then 30 emails an hour. Raise it under Authentication > Rate Limits if more players add an email.

## CrazyGames

Untick **Online Saves** in OnlineSaveSettings for that build. All of this is hidden then.

## Looking after it

- Saves are in the `game_private.saves` table. To delete a player's email, delete the user under Authentication > Users:
  their code keeps working.
- To try it in the game: type QUIRKY, then SAVE > Save code > OFFER or REMINDER.
