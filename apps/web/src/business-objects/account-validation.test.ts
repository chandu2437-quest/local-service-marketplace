import { describe, expect, it } from "vitest";
import { confirmPasswordProblem, emailProblem, nameProblem, passwordProblems, signInProblems, signUpProblems } from "./account-validation";

describe("nameProblem", () => {
  it.each(["Erin Example", "José Ñandú", "O'Brien-Smith Jr.", "  Pat  "])("accepts %s", (name) => expect(nameProblem(name)).toBeUndefined());
  it.each(["", "   ", "<script>", "12345", "Pat\u0007Bell", "a".repeat(201)])("refuses %j", (name) => expect(nameProblem(name)).toBeDefined());
});

describe("emailProblem", () => {
  it.each(["name@example.com", " Name@Example.co.uk ", "a.b+c@sub.example.org"])("accepts %s", (email) => expect(emailProblem(email)).toBeUndefined());
  it.each(["", "name", "name@", "@example.com", "name@example", "a b@example.com", "Bob <bob@example.com>", "a@@b.com"])("refuses %j", (email) =>
    expect(emailProblem(email)).toBeDefined(),
  );
});

describe("passwordProblems", () => {
  it("accepts a long passphrase", () => expect(passwordProblems("correct horse battery staple", "erin@example.com", "Erin Example")).toEqual([]));
  it("asks for a password when empty", () => expect(passwordProblems("")).toEqual(["Enter a password."]));
  it("reports length and variety together", () =>
    expect(passwordProblems("aaa")).toEqual(["Use at least 12 characters.", "Use at least 4 different characters."]));
  it("refuses an overlong password", () => expect(passwordProblems("abcd".repeat(40))).toContain("Use 128 characters or fewer."));
  it.each(["erin@example.com", "erin-2026-secret", "my-name-is-EXAMPLE-77"])("refuses %s because it contains the email or name", (password) =>
    expect(passwordProblems(password, "erin@example.com", "Erin Example")).toEqual(["Do not use your name or email address in your password."]),
  );
  it("ignores very short names and email parts", () => expect(passwordProblems("violet-kettle-harbour-92", "vi@example.org", "Vi Ok")).toEqual([]));
});

describe("confirmPasswordProblem", () => {
  it("needs the password twice", () => expect(confirmPasswordProblem("abc", "")).toBe("Enter your password again."));
  it("spots a mismatch, including case", () => expect(confirmPasswordProblem("Secret-words-12", "secret-words-12")).toBe("The two passwords do not match."));
  it("accepts a match", () => expect(confirmPasswordProblem("Secret-words-12", "Secret-words-12")).toBeUndefined());
});

describe("form-level checks", () => {
  it("lists every sign-up problem by field", () => {
    const problems = signUpProblems({ displayName: "", email: "nope", password: "short", confirmPassword: "different" });
    expect(Object.keys(problems).sort()).toEqual(["confirmPassword", "displayName", "email", "password"]);
  });
  it("passes a complete sign-up", () =>
    expect(signUpProblems({ displayName: "Erin Example", email: "erin@example.com", password: "violet-kettle-harbour-92", confirmPassword: "violet-kettle-harbour-92" })).toEqual({}));
  it("names the empty sign-in fields", () => {
    expect(signInProblems({ email: " ", password: "" })).toEqual({ email: ["Enter your email address."], password: ["Enter your password."] });
    expect(signInProblems({ email: "a@b.co", password: "x" })).toEqual({});
  });
});
