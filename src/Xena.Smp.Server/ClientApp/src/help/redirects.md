A redirect sends everybody who asks for a document type of a participant to another SMP.

**What happens**

- The SMP answers the redirect instead of endpoints, so a document type has either a redirect or endpoints. Delete the endpoints first.
- The list of document types of the participant names it like the others.
- Neither the SML nor the {directory} is told.

**Fields**

- **Target URL**: the whole address at the other SMP, with the participant and the document type.
- **Subject unique identifier**: of the certificate with which the other SMP signs. Senders compare it with the answer that they get there.
- **Certificate**: of the other SMP. Only OASIS BDXR SMP 2 has it in its answers.

**Copy** starts a new redirect with the values of this one, for another service group or document type. "Public data" shows what the SMP answers.
