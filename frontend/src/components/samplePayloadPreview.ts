import type { AiPayloadPreview } from "../api/ai";

/**
 * Made-up figures for the Privacy page before the user's first AI recommendation. Never the user's data, and never
 * sent anywhere: it only shows the shape of the payload and the checks. Merchants and account names are fictional.
 */
export const SAMPLE_PAYLOAD_PREVIEW: AiPayloadPreview = {
  payload: {
    schemaVersion: "sample",
    asOf: "2026-11-30",
    coverage: { accountTypes: ["checking", "savings", "credit"], monthsComplete: 3 },
    metrics: [
      { id: "income_monthly_mean", value: 4200, unit: "USD" },
      { id: "spending_monthly_mean", value: 3350, unit: "USD" },
      { id: "net_cash_flow_mean", value: 850, unit: "USD" },
      { id: "savings_rate", value: 0.202, unit: "ratio" },
    ],
    categories: [
      { code: "RENT_AND_UTILITIES", monthlyMean: 1450 },
      { code: "FOOD_AND_DRINK", monthlyMean: 620 },
      { code: "TRANSPORTATION", monthlyMean: 380 },
      { code: "GENERAL_MERCHANDISE", monthlyMean: 340 },
      { code: "ENTERTAINMENT", monthlyMean: 160 },
      { code: "PERSONAL_CARE", monthlyMean: 90 },
    ],
    recurring: [
      { category: "RENT_AND_UTILITIES", cadence: "monthly", monthlyCost: 1200, isSubscription: false },
      { category: "ENTERTAINMENT", cadence: "monthly", monthlyCost: 15.99, isSubscription: true },
      { category: "GENERAL_SERVICES", cadence: "yearly", monthlyCost: 8.25, isSubscription: true },
    ],
  },
  payloadJson: "",
  report: {
    passed: true,
    examples: [
      {
        date: "2026-11-14",
        description: "CORNER CAFE #0412 SPRINGFIELD",
        accountName: "Everyday Checking",
        mask: "1234",
        amount: -6.75,
        sentAs: "FOOD_AND_DRINK",
      },
      {
        date: "2026-11-03",
        description: "Payment to Alex for concert tickets",
        accountName: "Everyday Checking",
        mask: "1234",
        amount: -40,
        sentAs: "TRANSFER_OUT",
      },
      {
        date: "2026-11-01",
        description: "MAPLE STREET APARTMENTS RENT",
        accountName: "Everyday Checking",
        mask: "1234",
        amount: -1200,
        sentAs: "RENT_AND_UTILITIES",
      },
    ],
    withheld: [
      { field: "Transaction descriptions", count: 214 },
      { field: "Payees on person-to-person transfers", count: 9 },
      { field: "Account names", count: 3 },
      { field: "Bank names", count: 1 },
      { field: "Account number endings", count: 3 },
      { field: "Account balances", count: 3 },
    ],
    checks: [
      { id: "digit_run", label: "Card or account numbers (6+ digits in a row)", hits: 0, passed: true },
      { id: "email", label: "Email addresses", hits: 0, passed: true },
      { id: "url", label: "Web addresses", hits: 0, passed: true },
      { id: "phone", label: "Phone numbers", hits: 0, passed: true },
      { id: "user_identifier", label: "Your descriptions, account names, masks, name or email", hits: 0, passed: true },
      { id: "unknown_text", label: "Any text that is not one of our own codes or a date", hits: 0, passed: true },
    ],
  },
};
