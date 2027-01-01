This page shows the certificates that this server has read from its files, with their validity and authority.

- **Certificate of this SMP**: its key signs the answers, and the SMP identifies itself to the SML with it.
- **Trusted authorities**: whom the server trusts when it calls the SML, the {directory} and other SMPs.
- The {directory} can have a certificate and authorities of its own; otherwise it is called with those above.

Every server looks once a minute whether its files have changed. **Read the files again** does it at once, on the server that answers. If a file can not be read, the former certificates stay in use and the error is shown. Changes of the configuration itself, such as another path, need a restart. "Tasks and problems" warns three months before a certificate expires.
