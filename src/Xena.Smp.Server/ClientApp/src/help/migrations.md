A migration moves a participant between two SMPs of the same SML, without a time in which nobody is responsible.

**Give a participant away**

1. Start the migration. The SML gets a migration key, which is shown here.
2. Pass the participant ID and the key on to the operator of the other SMP, who confirms the migration there. From then on the SML leads to the other SMP.
3. **Check the DNS** shows which SMP is responsible. Senders may still ask here for a day; redirects to the new SMP, instead of the endpoints, serve them.
4. **Finish** deletes the service group here with everything below it. The SML is not asked whether the other SMP has confirmed, so do this last.

**New key** makes the former key useless. **Cancel** ends the migration in the SML; not every SML can do that, and then a new key has the same effect.

**Take a participant over**

Enter the participant ID and the key of the other operator. The SML then leads to this SMP, and an empty service group is created. Its endpoints, redirects and business card are made here afterwards. Tell the other operator that it has worked.

**Delete the record** removes only the line here. The SML and the service group stay as they are.
