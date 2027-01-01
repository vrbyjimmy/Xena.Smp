# Schemas

Copies of the published schemas of the specifications, embedded in Xena.Smp.Core (`SmpXmlSchemas`): the server
validates the XML of the write REST API against them, and the tests validate what Xena.Smp writes.

| Files | Source |
|---|---|
| `peppol-smp-types-v1-ext.xsd`, `peppol-identifiers-v1.xsd`, `peppol-directory-business-card-20160112.xsd`, `-20161123.xsd`, `-20180621.xsd` | [peppol-commons](https://github.com/phax/peppol-commons) (OpenPeppol) |
| `bdx-smp-201605.xsd` | OASIS BDXR SMP 1.0, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `bdxr2/**` | OASIS BDXR SMP 2.0, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `xmldsig-core-schema.xsd`, `xmldsig11-schema.xsd`, `ws-addr.xsd` | W3C, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `XAdES01903v132-201601.xsd`, `XAdES01903v141-201601.xsd` | ETSI, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `CCTS_CCT_SchemaModule.xsd` | UN/CEFACT, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `xena-smp-rest.xsd` | Xena.Smp: the XML of phoss-SMP that has no published schema, for its JSON and the OpenAPI document |

Each file keeps its own copyright notice.
