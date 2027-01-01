An endpoint tells senders where a participant receives a document type in a process: the transport profile, the URL of the Access Point and its certificate.

**What happens**

- The first endpoint of a document type and process adds both to the service group. Its page can also delete all endpoints of a process or document type at once.
- A participant can have several endpoints of one document type, process and transport profile only when their days of validity do not overlap.
- A document type has either endpoints or a redirect.
- When the business card of the participant is published in the {directory} and the settings say so, the {directory} is told of the change.

**Fields**

- **Access Point**: takes the URL and the certificate from a record of the Access Points; a change there changes all its endpoints. Or the endpoint has both of its own.
- **Valid from** and **Valid to**: senders do not use the endpoint outside of these days. It ends at the start of the last day.
- **Certificate**: that of the Access Point, in PEM format.
- **Technical contact**: an e-mail address or the URL of a page.
- **Business level signature** and **authentication level**: for networks with the OASIS specifications.

The service group, document type, process and transport profile of an endpoint can not change. **Copy** the endpoint, change them in the copy and delete the old one. Bulk changes in the administration replace a URL, a certificate, a contact or the validity in many endpoints at once.
