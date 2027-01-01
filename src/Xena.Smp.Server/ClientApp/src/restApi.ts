// The calls of the REST API for programs, as the README has them (restApi.test.ts compares them).

export interface RestCall {
  calls: string
  who: string
}

export const queries: RestCall[] = [
  { calls: 'Service group: GET /{participant}, OASIS BDXR SMP 2: GET /bdxr-smp-2/{participant}', who: 'anyone' },
  { calls: 'Service metadata (signed): GET /{participant}/services/{document type}, OASIS BDXR SMP 2: GET /bdxr-smp-2/{participant}/services/{document type}', who: 'anyone' },
  { calls: 'Complete service group: GET /complete/{participant}', who: 'anyone' },
  { calls: 'Business card: GET /businesscard/{participant}', who: 'anyone' },
]

export const management: RestCall[] = [
  { calls: 'PUT, DELETE /{participant} (?create-in-sml=false, ?delete-in-sml=false)', who: 'any user; the owner' },
  { calls: 'PUT, DELETE /{participant}/services/{document type} (endpoints or a redirect), DELETE /{participant}/services', who: 'the owner' },
  { calls: 'PUT /{participant}/services/{document type}/{process} (one endpoint), DELETE (the process)', who: 'the owner' },
  { calls: 'GET, PUT, DELETE /{participant}/customproperties[/{name}], PUT /{participant}/customproperties/{public or private}/{name}', who: 'anyone reads the public ones; the owner' },
  { calls: 'PUT, DELETE /businesscard/{participant}', who: 'the owner, when the Peppol Directory integration is on' },
  { calls: 'POST /businesscard/{participant}/push (tell the Peppol Directory again)', who: 'the owner' },
  { calls: 'GET /migration/outbound, /migration/inbound (?state=inprogress, migrated or cancelled)', who: 'the owner sees those of own participants; administrators all' },
  { calls: 'PUT /migration/outbound/{start, cancel, finalize}/{participant} (start?renew=true makes a new key)', who: 'the owner; administrators' },
  { calls: 'PUT /migration/inbound/{participant}/{key}, PUT /migration/inbound (the key in the body)', who: 'any user, who becomes the owner; for a participant that is here already its owner; administrators' },
  { calls: 'GET /list/{user}', who: 'the user' },
  { calls: 'GET /servicegroupids/all', who: 'any user' },
  { calls: 'GET /accesspoint/list, GET, PUT, DELETE /accesspoint/name/{name}, POST /accesspoint/name/{name}/use-for-matching-endpoints', who: 'administrators' },
  { calls: 'POST /endpoints/{url, technicalcontacturl, servicevalidity, certificate}/bulk-change (?wait=true waits for the result)', who: 'administrators' },
  { calls: 'GET /exchange/export/all/{xml or json}/v1, /exchange/export/outboundmigip/{xml or json}/v1', who: 'administrators' },
  { calls: 'GET /exchange/export/byowner/{user}/{xml or json}/v1, /exchange/export/specific/{participant}/{xml or json}/v1', who: 'the user or the owner; administrators' },
  { calls: 'PUT /exchange/import/{xml or json}/v1/{default owner} (?overwrite-existing=true, ?dry-run=true)', who: 'administrators' },
  { calls: 'GET /ping, /smp-ready, /smp-status/', who: 'anyone' },
  { calls: 'GET /smpquery/{participant}, /smpquery/{participant}/{document type}, /businesscardquery/{participant}', who: 'anyone, when Smp:Rest:RemoteQueryEnabled is on' },
]
