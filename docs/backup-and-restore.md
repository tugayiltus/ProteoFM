# Backup and restore

For the person who runs an installation. The reasons are in [ADR-0033](adr/0033-encrypted-signed-backups-and-an-isolated-restore.md).

Both scripts need Docker, `openssl` 3 or newer, and the folder of this project. `PROTEOFM_STATE` chooses the
installation; without it, it is the one in `deploy/.secrets`.

## Keep outside the server

| What | Why |
| --- | --- |
| Each backup folder | A backup on the disk that failed is lost with it. |
| `deploy/.secrets/key_ring` | Without it **nobody can open a backup**. Whoever has it can read and forge every backup. |
| `deploy/.secrets/settings.env` | The restore does not take it over. Write the new settings from it. |
| `deploy/.secrets/certificates` | Your own certificate authorities, if there are any. |

Keep `key_ring` apart from the backups: another place, with other people who can reach it. The passwords of the database
and of the storage are not needed; a new installation makes its own.

## Make a backup

```bash
tools/backup.sh /backups/2026-12-26
```

The installation has to run. People can go on working. The worker rests while the database and the files are copied, so
mail and scans come a little later. An existing folder is never overwritten, and an interrupted run leaves no folder with
this name.

The first time, and after each change of the secrets, copy them too. Move the file to its own place at once:

```bash
tools/backup.sh /backups/2026-12-26 --secrets /somewhere-else/secrets.tar
```

The scripts do not delete old backups and do not run on their own. Use the scheduler of the server, watch the exit code,
and copy the folder to another machine.

## Restore

A restore never writes into an installation that has data. It makes a new one beside the original or on another machine.

1. Check out the version that made the backup, or a newer one: `grep application= /backups/2026-12-26/manifest`.
2. Write the settings of the new installation. `COMPOSE_PROJECT_NAME` has to differ from the original, also on another
   machine. On the same machine the ports and `PROTEOFM_EDGE_SUBNET` have to differ too.

   ```bash
   export PROTEOFM_STATE=/srv/proteofm-restored
   mkdir -p "$PROTEOFM_STATE" && chmod 700 "$PROTEOFM_STATE"
   cp deploy/example.env "$PROTEOFM_STATE/settings.env"
   ```

3. Put the key ring of the original in place **before** the build. The build makes a new one if there is none, and the
   restore refuses that one. Then build the images and restore:

   ```bash
   tar -x -C "$PROTEOFM_STATE" -f /somewhere-else/secrets.tar key_ring
   chmod 444 "$PROTEOFM_STATE/key_ring"
   tools/server.sh build
   tools/restore.sh /backups/2026-12-26 --secrets /somewhere-else/secrets.tar
   ```

   `--secrets` also brings your own certificate authorities. Leave it out if you copied `key_ring` by hand. The script
   copies the encrypted backup into a private folder below `TMPDIR` and needs that much space there.
4. Compare the printed date with the backup that you want. The signature proves where a backup comes from, not that it
   is the newest.
5. Sign in and look at the work, a file and a report. Everybody has to sign in again. Links and codes that
   were sent by mail or text message no longer work: send open invitations again.
6. When this installation takes over, stop the original first. Then turn on mail, text messages and the
   identity providers:

   ```bash
   tools/server.sh outbound on
   ```

   Mail that waited in the backup is set aside, because the original may have sent it since. List it with
   `tools/server.sh migrator dead-letters --all` and send it with `tools/server.sh migrator retry-dead-letters --all`.
   If the original is gone for good and sent nothing after the backup, `tools/server.sh outbound on --send-waiting` sends
   it at once.

If the restore refuses the backup, it says why and changes nothing. If it fails later, it removes the containers
and volumes of the new installation again. The backup and the original stay as they are.

## The rehearsal

`tools/test-recovery.sh` does all of this with two installations of its own and compares them. It runs for each pull
request and writes `artifacts/recovery-report.md` with the downtime, the lost writes and the times of large lists. On
GitHub the report is the artifact `recovery-report`. Do not go live after a failed rehearsal.

It does not prove:

- that **your** backup can be restored. Restore one of your own at fixed times, on another machine.
- how long it takes with your amount of data. The rehearsal has 20,000 work orders and only a few small files.
- that the disk, the network and the other place for your backups work.
- a real mail server, a real identity provider or a public certificate. The gateway gets a new
  certificate after a restore.
- the way back from a newer version to an older one. There is none.

## If something fails

| Message | What to do |
| --- | --- |
| `The key ring is not the one of this backup` | Take the `key_ring` of the installation that made the backup. |
| `... is another key ring` | The build made a new one. If this installation was never started, delete that file and put the right one there. |
| `The signature of the backup is wrong` | Somebody changed the backup, or it comes from elsewhere. Take another one. |
| `The backup is damaged` | The copy is broken. Copy it again from the other place. |
| `The backup comes from a newer version` | Check out that version and build the images again. |
| `The private copy of the backup needs ...` | Set `TMPDIR` to a folder with more space that only you can write to. |
| `The installation ... is not empty` | Choose another `COMPOSE_PROJECT_NAME`. |
| `A stored file could not be read` | The storage lost a file that the database names. There is no backup until that is solved. |
