// Permission codes and display names of the National and Diaspora Exchange Program. The codes mirror
// Permissions.Exchange in the API, which enforces them; the UI only hides what a role cannot do.

export const EXCHANGE_NAME = "National and Diaspora Exchange Program";

export const EP = {
  view: "exchange.proposal.view",
  manage: "exchange.proposal.manage",
  decide: "exchange.proposal.decide",
  bankAccount: "exchange.bank_account.manage",
};

export const PROPOSAL_STATUS = {
  Submitted: { label: "Waiting for UGC", tone: "amber" },
  Accepted: { label: "Accepted, not paid yet", tone: "blue" },
  Paid: { label: "Paid", tone: "green" },
  Rejected: { label: "Rejected", tone: "red" },
};

/** ExchangeCourseMode in the API. */
export const COURSE_MODE = { Online: "Online", InPerson: "In person", Both: "Online and in person" };
