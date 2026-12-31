-- The PostgreSQL scripts of phoss-SMP in one file (https://github.com/phax/phoss-smp, V1 to V42), then the Access Points
-- (https://github.com/vrbyjimmy/phoss-smp). SchemaTests compares the database of the migrations with them.
--
--
-- Copyright (C) 2019-2026 Philip Helger and contributors
-- philip[at]helger[dot]com
--
-- Licensed under the Apache License, Version 2.0 (the "License");
-- you may not use this file except in compliance with the License.
-- You may obtain a copy of the License at
--
--         http://www.apache.org/licenses/LICENSE-2.0
--
-- Unless required by applicable law or agreed to in writing, software
-- distributed under the License is distributed on an "AS IS" BASIS,
-- WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
-- See the License for the specific language governing permissions and
-- limitations under the License.
--

-- V1__InitDatabase-5.2-PostgreSQL.sql

CREATE TABLE smp_user (
  username varchar(256) NOT NULL,
  password varchar(256) NOT NULL,
  PRIMARY KEY (username)
);

-- Disable as per v5.5.2
-- INSERT INTO smp_user VALUES ('peppol_user','Test1234');

CREATE TABLE smp_service_group (
  businessIdentifierScheme varchar(25) NOT NULL,
  businessIdentifier       varchar(50) NOT NULL,
  extension                text,
  PRIMARY KEY (businessIdentifierScheme,businessIdentifier)
);

CREATE TABLE smp_service_metadata (
  businessIdentifierScheme varchar(25)  NOT NULL,
  businessIdentifier       varchar(50)  NOT NULL,
  documentIdentifierScheme varchar(25)  NOT NULL,
  documentIdentifier       varchar(500) NOT NULL,
  extension                text,
  PRIMARY KEY (businessIdentifierScheme,businessIdentifier,documentIdentifierScheme,documentIdentifier),
  CONSTRAINT FK_smp_service_metadata_businessIdentifier FOREIGN KEY (businessIdentifierScheme, businessIdentifier) REFERENCES smp_service_group (businessIdentifierScheme, businessIdentifier) ON DELETE CASCADE ON UPDATE CASCADE
);

CREATE TABLE smp_process (
  businessIdentifierScheme varchar(25)  NOT NULL,
  businessIdentifier       varchar(50)  NOT NULL,
  documentIdentifierScheme varchar(25)  NOT NULL,
  documentIdentifier       varchar(500) NOT NULL,
  processIdentifierType    varchar(25)  NOT NULL,
  processIdentifier        varchar(200) NOT NULL,
  extension                text,
  PRIMARY KEY (businessIdentifierScheme,businessIdentifier,documentIdentifierScheme,documentIdentifier,processIdentifierType,processIdentifier),
  CONSTRAINT FK_smp_process_documentIdentifierScheme FOREIGN KEY (businessIdentifierScheme, businessIdentifier, documentIdentifierScheme, documentIdentifier) REFERENCES smp_service_metadata (businessIdentifierScheme, businessIdentifier, documentIdentifierScheme, documentIdentifier) ON DELETE CASCADE ON UPDATE CASCADE
);

CREATE TABLE smp_endpoint (
  businessIdentifierScheme      varchar(25)  NOT NULL,
  businessIdentifier            varchar(50)  NOT NULL,
  documentIdentifierScheme      varchar(25)  NOT NULL,
  documentIdentifier            varchar(500) NOT NULL,
  processIdentifierType         varchar(25)  NOT NULL,
  processIdentifier             varchar(200) NOT NULL,
  certificate                   text         NOT NULL,
  endpointReference             varchar(256) NOT NULL,
  minimumAuthenticationLevel    varchar(256) DEFAULT NULL,
  requireBusinessLevelSignature boolean      NOT NULL,
  serviceActivationDate         timestamp    DEFAULT NULL,
  serviceDescription            text         NOT NULL,
  serviceExpirationDate         timestamp    DEFAULT NULL,
  technicalContactUrl           varchar(256) NOT NULL,
  technicalInformationUrl       varchar(256) DEFAULT NULL,
  transportProfile              varchar(256) NOT NULL,
  extension                     text,
  PRIMARY KEY (businessIdentifierScheme,businessIdentifier,documentIdentifierScheme,documentIdentifier,processIdentifierType,processIdentifier,transportProfile),
  CONSTRAINT FK_smp_endpoint_documentIdentifierScheme FOREIGN KEY (businessIdentifierScheme, businessIdentifier, documentIdentifierScheme, documentIdentifier, processIdentifierType, processIdentifier) REFERENCES smp_process (businessIdentifierScheme, businessIdentifier, documentIdentifierScheme, documentIdentifier, processIdentifierType, processIdentifier) ON DELETE CASCADE ON UPDATE CASCADE
);

CREATE TABLE smp_ownership (
  businessIdentifierScheme varchar(25)  NOT NULL,
  businessIdentifier       varchar(50)  NOT NULL,
  username                 varchar(256) NOT NULL,
  PRIMARY KEY (businessIdentifierScheme,businessIdentifier,username),
  CONSTRAINT FK_smp_ownership_id FOREIGN KEY (businessIdentifierScheme, businessIdentifier) REFERENCES smp_service_group (businessIdentifierScheme, businessIdentifier) ON DELETE CASCADE ON UPDATE CASCADE,
  CONSTRAINT FK_smp_ownership_username FOREIGN KEY (username) REFERENCES smp_user (username) ON DELETE CASCADE ON UPDATE CASCADE
);

CREATE TABLE smp_service_metadata_redirection (
  businessIdentifierScheme varchar(25)  NOT NULL,
  businessIdentifier       varchar(50)  NOT NULL,
  documentIdentifierScheme varchar(25)  NOT NULL,
  documentIdentifier       varchar(500) NOT NULL,
  certificateUID           varchar(256) DEFAULT NULL,
  redirectionUrl           varchar(256) NOT NULL,
  extension                text,
  certificate              text,
  PRIMARY KEY (documentIdentifierScheme,businessIdentifier,businessIdentifierScheme,documentIdentifier),
  CONSTRAINT FK_smp_redirect_businessIdentifier FOREIGN KEY (businessIdentifierScheme, businessIdentifier) REFERENCES smp_service_group (businessIdentifierScheme, businessIdentifier) ON DELETE CASCADE ON UPDATE CASCADE
);

CREATE TABLE smp_bce (
  id          varchar(45)  NOT NULL,
  pid         varchar(255) NOT NULL,
  name        text         NOT NULL,
  country     varchar(3)   NOT NULL,
  geoinfo     text,
  identifiers text,
  websites    text,
  contacts    text,
  addon       text,
  regdate     date DEFAULT NULL,
  PRIMARY KEY (id)
);

-- V3__ParticipantMigration-PostgreSQL.sql

CREATE TABLE smp_pmigration (
  id        varchar(45)  NOT NULL,
  direction varchar(45)  NOT NULL,
  state     varchar(45)  NOT NULL,
  pid       varchar(255) NOT NULL,
  initdt    timestamp    NOT NULL,
  migkey    varchar(45)  NOT NULL,
  PRIMARY KEY (id)
);

-- V4__TransportProfile-PostgreSQL.sql

CREATE TABLE smp_tprofile (
  id         varchar(45) NOT NULL,
  name       text        NOT NULL,
  deprecated boolean     NOT NULL,
  PRIMARY KEY (id)
);

-- V6__Audit-PostgreSQL.sql

CREATE TABLE smp_audit (
  id         serial,
  dt         timestamp    NOT NULL,
  userid     varchar(20)  NOT NULL,
  actiontype varchar(10)  NOT NULL,
  success    boolean      NOT NULL,
  action     text,
  PRIMARY KEY (id)
);

-- V7__Role-PostgreSQL.sql

CREATE TABLE smp_secrole (
  id             varchar(45)  NOT NULL,
  creationdt     timestamp,
  creationuserid varchar(20),
  lastmoddt      timestamp,
  lastmoduserid  varchar(20),
  deletedt       timestamp,
  deleteuserid   varchar(20),
  attrs          text,
  name           varchar(255) NOT NULL,
  description    text,
  PRIMARY KEY (id)
);

-- V8__User-PostgreSQL.sql

CREATE TABLE smp_secuser (
  id             varchar(45)  NOT NULL,
  creationdt     timestamp,
  creationuserid varchar(20),
  lastmoddt      timestamp,
  lastmoduserid  varchar(20),
  deletedt       timestamp,
  deleteuserid   varchar(20),
  attrs          text,
  loginname      text         NOT NULL,
  email          text,
  pwalgo         varchar(100) NOT NULL,
  pwsalt         text         NOT NULL,
  pwhash         text         NOT NULL,
  firstname      text,
  lastname       text,
  description    text,
  locale         varchar(20),
  lastlogindt    timestamp,
  logincount     integer,
  failedlogins   integer,
  disabled       boolean      NOT NULL,
  PRIMARY KEY (id)
);

-- V9__UserGroup-PostgreSQL.sql

CREATE TABLE smp_secusergroup (
  id             varchar(45)  NOT NULL,
  creationdt     timestamp,
  creationuserid varchar(20),
  lastmoddt      timestamp,
  lastmoduserid  varchar(20),
  deletedt       timestamp,
  deleteuserid   varchar(20),
  attrs          text,
  name           varchar(255) NOT NULL,
  description    text,
  userids        text,
  roleids        text,
  PRIMARY KEY (id)
);

-- V13__Settings-PostgreSQL.sql

CREATE TABLE smp_settings (
  id    varchar(45)  NOT NULL,
  value varchar(500),
  PRIMARY KEY (id)
);

COMMENT ON COLUMN smp_settings.id     IS 'Internal ID';
COMMENT ON COLUMN smp_settings.value  IS 'The action and arguments that were performed';

-- V15 is Java code of phoss-SMP (moves the users to smp_secuser); of the structure it changes this

ALTER TABLE smp_ownership DROP CONSTRAINT FK_smp_ownership_username;
DROP TABLE smp_user;

-- V16__RedirectionRename-PostgreSQL.sql

ALTER TABLE smp_service_metadata_redirection RENAME TO smp_service_metadata_red;

-- V17__SecUserTypeChange-PostgreSQL.sql

ALTER TABLE smp_secuser ALTER COLUMN loginname TYPE varchar(200);
ALTER TABLE smp_secuser ALTER COLUMN loginname SET NOT NULL;
ALTER TABLE smp_secuser ALTER COLUMN email TYPE varchar(200);

-- V18__BCEAddNames-PostgreSQL.sql

ALTER TABLE smp_bce ADD COLUMN names text;
ALTER TABLE smp_bce ALTER COLUMN name DROP NOT NULL;

-- V19__RedirectionUrlLength-PostgreSQL.sql

ALTER TABLE smp_service_metadata_red
  ALTER COLUMN redirectionUrl TYPE text,
  ALTER COLUMN redirectionUrl SET NOT NULL;

-- V20__UserToken-PostgreSQL.sql

CREATE TABLE smp_secusertoken (
  id             varchar(45)  NOT NULL,
  creationdt     timestamp,
  creationuserid varchar(20),
  lastmoddt      timestamp,
  lastmoduserid  varchar(20),
  deletedt       timestamp,
  deleteuserid   varchar(20),
  attrs          text,
  accesstokens   text,
  userid         varchar(45) NOT NULL,
  description    text,
  PRIMARY KEY (id)
);

-- V22__ServiceGroupMaxLenChange-PostgreSQL.sql

-- Change type from "varchar(50)" to "varchar(135)"
ALTER TABLE smp_service_group        ALTER COLUMN businessIdentifier TYPE varchar(135);
ALTER TABLE smp_service_metadata     ALTER COLUMN businessIdentifier TYPE varchar(135);
ALTER TABLE smp_process              ALTER COLUMN businessIdentifier TYPE varchar(135);
ALTER TABLE smp_endpoint             ALTER COLUMN businessIdentifier TYPE varchar(135);
ALTER TABLE smp_ownership            ALTER COLUMN businessIdentifier TYPE varchar(135);
ALTER TABLE smp_service_metadata_red ALTER COLUMN businessIdentifier TYPE varchar(135);

-- V23__TomcatSession-PostgreSQL.sql

CREATE TABLE tomcat_sessions (
  session_id     varchar(100)  NOT NULL,
  valid_session  char(1)       NOT NULL DEFAULT '1',
  max_inactive   integer       NOT NULL,
  last_access    bigint        NOT NULL,
  app_name       varchar(255),
  session_data   bytea,
  PRIMARY KEY (session_id)
);

CREATE INDEX idx_app_name ON tomcat_sessions (app_name);

COMMENT ON TABLE tomcat_sessions IS 'Tomcat Persistent Session Storage';

-- V24__SMLInfo-PostgreSQL.sql

CREATE TABLE smp_sml_info (
  id                varchar(45)  NOT NULL,
  displayname       varchar(256) NOT NULL,
  dnszone           varchar(256) NOT NULL,
  serviceurl        varchar(500) NOT NULL,
  managesmp         varchar(256) NOT NULL,
  manageparticipant varchar(256) NOT NULL,
  clientcert        boolean      NOT NULL,
  PRIMARY KEY (id)
);

-- V26__SysMigration-PostgreSQL.sql

CREATE TABLE smp_sys_migration (
  migration_id varchar(256) NOT NULL,
  execution_dt timestamp    NOT NULL,
  success      boolean      NOT NULL,
  error_msg    text
);

CREATE INDEX idx_smp_sys_migration_mid ON smp_sys_migration (migration_id);

-- V28__SysMessage-PostgreSQL.sql

CREATE TABLE smp_sys_message (
  messagetype varchar(1) NOT NULL,
  lastupdate  timestamp,
  message     text
);

-- V30__LongRunningJob-PostgreSQL.sql

CREATE TABLE smp_long_running_job (
  id       varchar(45) NOT NULL,
  start_dt timestamp   NOT NULL,
  job_data text        NOT NULL,
  PRIMARY KEY (id)
);

-- V32__ServiceGroupCustomProperties-PostgreSQL.sql

ALTER TABLE smp_service_group ADD COLUMN customproperties text NULL;

-- V33__EndpointID-PostgreSQL.sql

ALTER TABLE smp_endpoint ADD COLUMN id varchar(45) NOT NULL DEFAULT '';
UPDATE smp_endpoint SET id = gen_random_uuid()::varchar WHERE id = '';
ALTER TABLE smp_endpoint DROP CONSTRAINT smp_endpoint_pkey;
ALTER TABLE smp_endpoint ADD PRIMARY KEY (id);
CREATE INDEX IX_smp_endpoint_process ON smp_endpoint (businessIdentifierScheme, businessIdentifier, documentIdentifierScheme, documentIdentifier, processIdentifierType, processIdentifier);

-- V34__LongRunningJobColumnLength-PostgreSQL.sql

-- empty

-- V35__LongRunningJobType-PostgreSQL.sql

-- ph-oton 10.4.0 added the job type to the long running job results
ALTER TABLE smp_long_running_job ADD COLUMN job_type varchar(100);
CREATE INDEX IX_smp_long_running_job_jt ON smp_long_running_job (job_type);

-- V36__UserIDMaxLenChange-PostgreSQL.sql

-- Change type from "varchar(20)" to "varchar(45)"
ALTER TABLE smp_secrole      ALTER COLUMN creationuserid TYPE varchar(45);
ALTER TABLE smp_secrole      ALTER COLUMN lastmoduserid  TYPE varchar(45);
ALTER TABLE smp_secrole      ALTER COLUMN deleteuserid   TYPE varchar(45);
ALTER TABLE smp_secuser      ALTER COLUMN creationuserid TYPE varchar(45);
ALTER TABLE smp_secuser      ALTER COLUMN lastmoduserid  TYPE varchar(45);
ALTER TABLE smp_secuser      ALTER COLUMN deleteuserid   TYPE varchar(45);
ALTER TABLE smp_secusergroup ALTER COLUMN creationuserid TYPE varchar(45);
ALTER TABLE smp_secusergroup ALTER COLUMN lastmoduserid  TYPE varchar(45);
ALTER TABLE smp_secusergroup ALTER COLUMN deleteuserid   TYPE varchar(45);
ALTER TABLE smp_secusertoken ALTER COLUMN creationuserid TYPE varchar(45);
ALTER TABLE smp_secusertoken ALTER COLUMN lastmoduserid  TYPE varchar(45);
ALTER TABLE smp_secusertoken ALTER COLUMN deleteuserid   TYPE varchar(45);

-- The executing user ID of an audit item is a user ID as well
ALTER TABLE smp_audit        ALTER COLUMN userid         TYPE varchar(45);

-- V37__UserTotp-PostgreSQL.sql

CREATE TABLE smp_sectotp (
  userid   varchar(45)  NOT NULL,
  secret   varchar(128) NOT NULL,
  enabled  boolean      NOT NULL,
  regdt    timestamp    NOT NULL,
  lastslot bigint,
  reccodes varchar(4000),
  PRIMARY KEY (userid)
);

COMMENT ON TABLE  smp_sectotp          IS 'SMP User TOTP enrollments';
COMMENT ON COLUMN smp_sectotp.userid   IS 'The ID of the user this enrollment belongs to';
COMMENT ON COLUMN smp_sectotp.secret   IS 'The Base32 encoded shared secret';
COMMENT ON COLUMN smp_sectotp.enabled  IS 'Was the enrollment confirmed by the user?';
COMMENT ON COLUMN smp_sectotp.regdt    IS 'The date and time the enrollment was created';
COMMENT ON COLUMN smp_sectotp.lastslot IS 'The last successfully used TOTP time slot';
COMMENT ON COLUMN smp_sectotp.reccodes IS 'The newline separated hashes of the unused recovery codes';

-- V38__MissingIndexes-PostgreSQL.sql

-- smp_ownership: the FK to smp_user is unindexed, and "username" is the trailing PK column
CREATE INDEX IX_smp_ownership_username ON smp_ownership (username);

-- smp_bce: the PK is "id" only, but Business Cards are always accessed by "pid"
-- DB2, MySQL and SQL Server have this index since V1
CREATE INDEX IX_smp_bce_pid ON smp_bce (pid);

-- smp_service_metadata_red: the PK starts with "documentIdentifierScheme", so lookups by service group alone cannot use it
CREATE INDEX IX_smp_smr_participant ON smp_service_metadata_red (businessIdentifierScheme, businessIdentifier);

-- smp_endpoint: the transport profile usage check counts rows by "transportProfile"
CREATE INDEX IX_smp_endpoint_tprofile ON smp_endpoint (transportProfile);

-- smp_pmigration: listed by direction [and state], deleted by "pid"
CREATE INDEX IX_smp_pmigration_dir_state ON smp_pmigration (direction, state);
CREATE INDEX IX_smp_pmigration_pid ON smp_pmigration (pid);

-- smp_audit: grows unbounded, is listed ordered by "dt" and filtered by "userid"
CREATE INDEX IX_smp_audit_dt ON smp_audit (dt);
CREATE INDEX IX_smp_audit_userid ON smp_audit (userid);

-- smp_secuser: the login path resolves users by login name and by email
-- DB2 and SQL Server have the login name index since V8
CREATE INDEX IX_smp_secuser_loginname ON smp_secuser (loginname);
CREATE INDEX IX_smp_secuser_email ON smp_secuser (email);

-- smp_secusertoken: token to user resolution
CREATE INDEX IX_smp_secusertoken_userid ON smp_secusertoken (userid);

-- V39__NullableColumns-PostgreSQL.sql

-- Only Oracle is affected

-- V40__ServiceGroupLastMod-PostgreSQL.sql

-- Last modification of the participant (Service Group, Service Information, endpoints, Redirects)
-- Used for the HTTP "Last-Modified" header - see issue #597
ALTER TABLE smp_service_group ADD COLUMN lastmoddt timestamp NULL;

-- V41__UserTotpConfirmationAndUserSettings-PostgreSQL.sql

-- The date and time the TOTP enrollment was confirmed by the user (8.9.0+)
ALTER TABLE smp_sectotp ADD COLUMN confdt timestamp NULL;

COMMENT ON COLUMN smp_sectotp.confdt IS 'The date and time the enrollment was confirmed';

-- Generic per-user settings, written by the ph-oton UserSettingsManagerJDBC (8.9.0+)
-- One row per user and setting key. The primary key starts with 'userid', so it also serves the
-- lookup of all settings of one user. 'settingvalue' is nullable, because Oracle stores an empty
-- string as NULL - the manager never writes NULL but deletes the row instead.
CREATE TABLE smp_secusersetting (
  userid        varchar(45)  NOT NULL,
  settingkey    varchar(255) NOT NULL,
  settingvalue  text,
  lastmoddt     timestamp,
  lastmoduserid varchar(45),
  PRIMARY KEY (userid, settingkey)
);

COMMENT ON TABLE  smp_secusersetting               IS 'SMP generic per-user settings';
COMMENT ON COLUMN smp_secusersetting.userid        IS 'The ID of the user this setting belongs to';
COMMENT ON COLUMN smp_secusersetting.settingkey    IS 'The unified (trimmed, lower case) setting key';
COMMENT ON COLUMN smp_secusersetting.settingvalue  IS 'The setting value';
COMMENT ON COLUMN smp_secusersetting.lastmoddt     IS 'The date and time of the last modification';
COMMENT ON COLUMN smp_secusersetting.lastmoduserid IS 'The ID of the user who last modified the setting';

-- V42__SysTablesPrimaryKey-PostgreSQL.sql

-- Add a surrogate primary key to 'smp_sys_migration' and 'smp_sys_message' (8.9.0+)
-- Every table needs a primary key, also tables that are only appended to: MySQL InnoDB Cluster /
-- Group Replication rejects the first INSERT into a table without one, and replication tools need
-- it to address a row. 'smp_sys_migration' may contain the same migration ID several times (one row
-- per attempt) and 'smp_sys_message' holds at most one row, so neither has a natural key.
-- Existing rows are numbered automatically. The ph-oton SystemMigrationManagerJDBC and
-- SystemMessageManagerJDBC neither insert nor read the column.
-- An installation that already has its own primary key on one of these tables must remove it before
-- this migration runs, otherwise the migration fails. On MySQL this is e.g. the invisible column
-- 'my_row_id', created if the setting 'sql_generate_invisible_primary_key' was enabled when the
-- table was created ("ERROR 1075: Incorrect table definition; there can be only one auto column"),
-- or a key column added by an administrator ("ERROR 1068: Multiple primary key defined").
ALTER TABLE smp_sys_migration ADD COLUMN id serial;
ALTER TABLE smp_sys_migration ADD PRIMARY KEY (id);
ALTER TABLE smp_sys_message ADD COLUMN id serial;
ALTER TABLE smp_sys_message ADD PRIMARY KEY (id);

-- V39__AccessPoint-PostgreSQL.sql of the Access Points

CREATE TABLE smp_access_point (
  id                varchar(45)  NOT NULL,
  name              varchar(64)  NOT NULL,
  endpointReference varchar(256) DEFAULT NULL,
  certificate       text         DEFAULT NULL,
  PRIMARY KEY (id)
);

CREATE UNIQUE INDEX UX_smp_access_point_name ON smp_access_point (name);

ALTER TABLE smp_endpoint
  ALTER COLUMN endpointReference DROP NOT NULL,
  ALTER COLUMN certificate DROP NOT NULL;

ALTER TABLE smp_endpoint ADD COLUMN accessPointID varchar(45) DEFAULT NULL;
CREATE INDEX IX_smp_endpoint_accessPointID ON smp_endpoint (accessPointID);

ANALYZE smp_endpoint;
ANALYZE smp_access_point;
