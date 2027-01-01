A service group is one participant of the network, by its participant ID. Its endpoints, redirects and business card belong to it.

**What happens**

- **Create**: when the SML is used and "Register the participant in the SML" is checked, the participant is registered there first. If that fails, the service group is not created; if the database fails afterwards, the registration is taken back.
- **Save**: the owner, the custom properties and the extension can change, the participant ID can not. Neither the SML nor the {directory} is told.
- **Copy** starts a new service group with the owner, custom properties and extension of this one. Endpoints, redirects and the business card are not copied.
- **Delete** deletes everything below it too. With "Delete the participant in the SML too" it is removed from the SML first; if that fails, nothing is deleted. Without it the SML goes on sending everybody to this SMP, which then answers 404.

**Fields**

- **Owner**: the only user who can change the service group by the REST API. In this administration all users with the role "Config" can.
- **Custom properties**: names of letters, digits, dots, dashes and underscores. Those that are visible to everybody can be read by the REST API without a login.
- **Extension**: for the answers of the SMP. For the Peppol specification it must be XML.

**Check the DNS**

It asks the DNS of the selected SML which SMP is responsible for a participant. What is not found can be registered in the SML here, what is found can be removed from it; the service group itself stays as it is. A change can take an hour until the DNS shows it. For the differences of all service groups there is the SML comparison in the administration.
