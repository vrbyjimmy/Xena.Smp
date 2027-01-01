A bulk change replaces one value wherever it is used: the URL, the certificate, the technical contact or the validity of endpoints, or the owner of service groups. Choose the kind, then the value to replace.

- It runs in the background, one at a time, and either changes everything or nothing. The list of jobs has the result.
- Only the same value is replaced, no part of one. A certificate is the same whatever its line breaks are.
- The **URL** and the **certificate** of Access Points change too when all service groups are chosen.
- The **validity** is set for all endpoints of a document type. It is not checked whether endpoints overlap afterwards, or end before they start when only one of the days changes.
- After a change of the **owner** the former owner can not change the service groups by the REST API any more.
- The {directory} is not told. A bulk change can not be taken back, but for most of them the opposite one can be made.
