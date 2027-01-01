-- A report says it found a credential or a secret: the closed list of the motives, from the 202612152300, gains one and loses none. No row, column or event changes.
ALTER TABLE content.personal_data_report
    DROP CONSTRAINT personal_data_report_motive_listed,
    ADD CONSTRAINT personal_data_report_motive_listed CHECK (motive IN ('name', 'place', 'context', 'contact', 'credential', 'other'));
