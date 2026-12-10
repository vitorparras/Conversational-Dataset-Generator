-- The password in force of a person is the last one set, which the screen gate reads on every request: the index finds that row without reading the rest of what was
-- done to the person.
CREATE INDEX person_change_last_password_set ON public.person_change (person_id, id) WHERE kind = 'password_set';
