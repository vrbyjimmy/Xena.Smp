Users log in to this administration, own service groups and call the REST API.

- The **user groups** give a user the rights. "Config user" and "Administrators" may log in here; only administrators reach the pages of users, the SML, jobs and the server. A user without a group can only use the REST API.
- A **disabled** user can neither log in nor call the REST API. The service groups stay.
- **Unlock** ends the pause after too many wrong passwords.
- **Turn the two-factor login off** helps a user who has lost the authenticator app and the recovery codes.
- An **API token** replaces the password in the REST API. It is shown once. Revoke it when it is not needed any more.

The last administrator can not be deleted or disabled, and nobody can delete the own user.
