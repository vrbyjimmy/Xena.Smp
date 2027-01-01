A business card has what everybody may know of a participant: names, country, identifiers and contacts. The {directory} makes it searchable. A service group has at most one, with one or more entities.

**What happens**

- The card is public at `/businesscard/` of this SMP.
- When the settings say that the {directory} is told of changes, it is told in the background when a card is saved or deleted, and when the endpoints of a participant with a card change. The {directory} then reads the card from this SMP.
- **Send to the Directory** does that now for one card, and shows whether it worked. **Send all** does it for all cards as a job.
- A failure to tell the {directory} does not undo the change here. Send the card again later.

**Fields**

- Each entity needs a name and a country. A name can have its language.
- Identifiers need their kind and value. A website is a whole URL.

**Copy** starts a card of another service group with the same entities. A deleted service group takes its card with it.
