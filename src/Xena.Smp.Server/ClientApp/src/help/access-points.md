An Access Point has the URL and the certificate that many endpoints share. When either changes, it is changed here once and counts for all of them.

- **New endpoints** choose the Access Point instead of a URL and certificate of their own.
- **Existing endpoints** with the same certificate can be switched over: "Use it in matching endpoints" on the page of the Access Point.
- The **name** is how the REST API refers to it, as `accesspoint:` and the name.
- An Access Point that endpoints use can not be deleted.

Only administrators change Access Points.
