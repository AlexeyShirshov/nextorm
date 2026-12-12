-- +goose Up
CREATE TABLE "public"."scaffold_items" (
    "id" integer NOT NULL,
    "note" text,
    PRIMARY KEY ("id")
);
