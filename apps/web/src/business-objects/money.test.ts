import { describe, expect, it } from "vitest";
import { formatMoney, minorToInput, moneyProblem, parseMoney, toInt } from "./money";

describe("parseMoney", () => {
  it.each([
    ["70", 7000],
    ["70.5", 7050],
    ["70.05", 7005],
    ["$1,250.00", 125000],
    [" 0.07 ", 7],
    [".5", 50],
    ["12.", 1200],
    ["0", 0],
    ["100000", 10000000],
  ])("reads %s as %i cents", (text, cents) => {
    expect(parseMoney(text)).toEqual({ ok: true, amount: cents });
  });

  it("is exact where floating point is not", () => {
    // 19.99 * 100 and 0.29 * 100 are not whole numbers in binary floating point.
    expect(parseMoney("19.99")).toEqual({ ok: true, amount: 1999 });
    expect(parseMoney("0.29")).toEqual({ ok: true, amount: 29 });
    expect(parseMoney("1.15")).toEqual({ ok: true, amount: 115 });
  });

  it.each([
    ["", "empty"],
    ["   ", "empty"],
    ["abc", "invalid"],
    ["1.234", "invalid"],
    ["1e3", "invalid"],
    ["1,2", "invalid"],
    ["--1", "invalid"],
    ["-5", "negative"],
    ["100000.01", "tooLarge"],
    ["99999999999999999999", "tooLarge"],
  ])("rejects %j as %s", (text, reason) => {
    expect(parseMoney(text)).toEqual({ ok: false, reason });
  });

  it("allows a discount only when asked", () => {
    expect(parseMoney("-10.50", { allowNegative: true })).toEqual({ ok: true, amount: -1050 });
    expect(parseMoney("-$5", { allowNegative: true })).toEqual({ ok: true, amount: -500 });
    expect(parseMoney("-0")).toEqual({ ok: true, amount: 0 });
  });

  it("explains each problem in plain language", () => {
    expect(moneyProblem("invalid")).toContain("dollars and cents");
    expect(moneyProblem("negative")).toContain("0 or more");
  });
});

describe("formatMoney", () => {
  it("formats cents with the currency symbol", () => {
    expect(formatMoney(7000, "USD")).toBe("$70.00");
    expect(formatMoney(5, "USD")).toBe("$0.05");
    expect(formatMoney(123456789, "USD")).toBe("$1,234,567.89");
    expect(formatMoney(-1050, "USD")).toBe("-$10.50");
  });

  it("accepts the numeric strings the API types allow", () => {
    expect(formatMoney("1999", "USD")).toBe("$19.99");
  });

  it("respects currencies without minor units", () => {
    expect(formatMoney(500, "JPY")).toBe("¥500");
  });
});

describe("minorToInput and toInt", () => {
  it("round-trips with parseMoney", () => {
    for (const cents of [0, 1, 99, 100, 1999, 7000, 10000000]) {
      const parsed = parseMoney(minorToInput(cents));
      expect(parsed).toEqual({ ok: true, amount: cents });
    }
    expect(minorToInput(-250)).toBe("-2.50");
  });

  it("reads integers given as numbers or strings", () => {
    expect(toInt("42")).toBe(42);
    expect(toInt(42)).toBe(42);
    expect(toInt(null)).toBe(0);
    expect(toInt("x")).toBe(0);
  });
});
