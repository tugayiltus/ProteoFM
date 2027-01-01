# Troubleshooting for server operators

People who use ProteoFM find help in the guide of their language. This page is for whoever runs the server.

| What you see | Cause and remedy |
| --- | --- |
| The browser warns about the certificate | The installation has its own certificate authority. Import the output of `tools/server.sh certificate`, or set a public host name in `deploy/.secrets/settings.env`. |
| `start` reports a used port | Another program uses it. Change the ports in `deploy/.secrets/settings.env` and start again. |
| No mail arrives | In development mails stay in the mailbox at `http://127.0.0.1:8025`. Otherwise check the mail settings and run `tools/server.sh migrator dead-letters`. |
| Mails were given up after a long outage | Correct the cause, then run `tools/server.sh migrator retry-dead-letters`. |
| A provider test says that the address is not approved | Add the host to the approved hosts in `deploy/.secrets/settings.env` and restart. |
| A mail domain stays unverified | Check that it belongs to the organization, then use `tools/server.sh migrator verify-domain`. |
| The API or the worker stops right after the start | Its log names the settings that belong to the example. Change them in `deploy/.secrets/settings.env`, or set `Installation__Development=true` on a computer that serves nobody else. |
| The start says that a shared key belongs to another certificate | Put the `key_ring` that belongs to this installation back into `deploy/.secrets`. Do not delete the keys: second factors and provider secrets depend on them. |
| Mails fail with `MailEncryptionException` | The mail server offers no encryption, or its certificate is not trusted or has another name. Check `Mail__Host`, `Mail__Port` and `Mail__Security`. Nothing was sent. |
| New files stay closed for a long time | The scanner does not answer, or it still loads its signatures, which takes some minutes after a start. Look at `tools/server.sh compose logs scanner scanner-updates`. Files stay closed until it works. |
| An image is refused with `images.unavailable` | The image service does not run. Look at `tools/server.sh compose logs images` and start again. Nothing was stored. |
| Nobody can confirm a phone number | Text messages are off, and a real provider is not connected yet. |
| A translation or assistance server is refused | The operator has to add its host to the approved hosts in `deploy/.secrets/settings.env` and restart. |
| A backup or a restore fails | See the table in [backup and restore](../backup-and-restore.md). |
| Something else | `tools/server.sh compose ps` shows the state, `tools/server.sh compose logs api worker` the logs. A trace id from an error message finds the matching lines. |

## Rights at an identity provider

ProteoFM needs very little from a provider, for example Keycloak:

- A client of its own for each organization, with the sign-in by authorization code and the exact return address that
  ProteoFM shows. Turn off every other way to sign in, and service accounts.
- Only the scopes `openid`, `profile` and `email`. ProteoFM ignores groups and roles, so do not send them.
- No administrator right and no access to the administration interface of the provider.
- For a directory server, an account that may search and read the people who sign in, and nothing else. It must not
  change entries or read passwords.

Who may do what is decided in ProteoFM alone.
