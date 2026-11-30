/**
 * Instant checks for the sign-up and sign-in forms. They mirror the server's rules so
 * people see problems as they type; the server remains the authority and also refuses
 * common passwords, which are not listed in the browser.
 */

export const passwordMinLength = 12;
export const passwordMaxLength = 128;
const minUniqueCharacters = 4;

const compact = (text: string) => text.toLowerCase().replace(/[^\p{L}\p{N}]/gu, "");

export function nameProblem(name: string): string | undefined {
  const value = name.trim();
  if (value === "") return "Enter your name.";
  if (value.length > 200) return "Use 200 characters or fewer.";
  if (/[<>\p{Cc}]/u.test(value)) return "Remove unusual characters such as < and >.";
  if (!/\p{L}/u.test(value)) return "Enter your name using letters.";
  return undefined;
}

export function emailProblem(email: string): string | undefined {
  const value = email.trim();
  if (value === "") return "Enter your email address.";
  // One @, something before it, and a domain with a dot. The server checks more strictly.
  if (value.length > 320 || !/^[^\s@<>]+@[^\s@<>]+\.[^\s@<>]+$/.test(value)) return "Enter a valid email address, for example name@example.com.";
  return undefined;
}

export function passwordProblems(password: string, email = "", name = ""): string[] {
  if (password === "") return ["Enter a password."];
  const problems: string[] = [];
  if (password.length < passwordMinLength) problems.push(`Use at least ${passwordMinLength} characters.`);
  if (password.length > passwordMaxLength) problems.push(`Use ${passwordMaxLength} characters or fewer.`);
  if (new Set(password).size < minUniqueCharacters) problems.push(`Use at least ${minUniqueCharacters} different characters.`);
  if (problems.length > 0) return problems;

  const normalized = compact(password);
  const details = [compact(email), compact(email.split("@")[0] ?? ""), ...name.split(/\s+/).map(compact)];
  if (details.some((detail) => detail.length >= 4 && normalized.includes(detail)))
    problems.push("Do not use your name or email address in your password.");
  return problems;
}

export function confirmPasswordProblem(password: string, confirmation: string): string | undefined {
  if (confirmation === "") return "Enter your password again.";
  return password === confirmation ? undefined : "The two passwords do not match.";
}

export type SignUpValues = { displayName: string; email: string; password: string; confirmPassword: string };

/** Every problem on the sign-up form, keyed by field name. Empty when the form can be sent. */
export function signUpProblems(values: SignUpValues): Record<string, string[]> {
  const problems: Record<string, string[]> = {};
  const name = nameProblem(values.displayName);
  if (name) problems.displayName = [name];
  const email = emailProblem(values.email);
  if (email) problems.email = [email];
  const password = passwordProblems(values.password, values.email, values.displayName);
  if (password.length > 0) problems.password = password;
  const confirmation = confirmPasswordProblem(values.password, values.confirmPassword);
  if (confirmation) problems.confirmPassword = [confirmation];
  return problems;
}

export function signInProblems(values: { email: string; password: string }): Record<string, string[]> {
  const problems: Record<string, string[]> = {};
  if (values.email.trim() === "") problems.email = ["Enter your email address."];
  if (values.password === "") problems.password = ["Enter your password."];
  return problems;
}
