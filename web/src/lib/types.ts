export type ClaimStatus = 'Submitted' | 'InReview' | 'Paid' | 'PartiallyPaid' | 'Denied'
export type DocStatus = 'Processing' | 'NeedsReview' | 'Imported'

export type ClaimRow = {
  id: number; claimNumber: string; status: ClaimStatus; dateOfService: string
  billedAmount: number; paidAmount: number | null; payer: string
}
export type ClaimPage = { total: number; page: number; pageSize: number; items: ClaimRow[] }
export type Payer = { id: number; name: string; payerCode: string }

export type ClaimDetail = {
  id: number; claimNumber: string; status: ClaimStatus; dateOfService: string
  billedAmount: number; allowedAmount: number | null; paidAmount: number | null; denialReason: string | null
  patientPaidAmount: number; patientBalance: number | null
  payer: string
  patient: { id: number; firstName: string; lastName: string; dateOfBirth: string; memberId: string } | null
  lines: { lineNumber: number; cptCode: string; icdCodes: string[]; units: number; chargeAmount: number }[]
  history: { fromStatus: ClaimStatus | null; toStatus: ClaimStatus; changedBy: string; changedAt: string; note: string | null }[]
}

export type ClaimSummary = {
  total: number; billed: number; paid: number
  byStatus: { status: ClaimStatus; count: number }[]
  denialReasons: { reason: string; count: number }[]
  byPayer: { payer: string; billed: number; paid: number }[]
  perDay: { day: string; count: number }[]
}

export type DocRow = {
  id: string; originalFileName: string; status: DocStatus; claimId: number | null
  uploadedAt: string; uploadedBy: string; reviewReasons: string[]
}

export type ExtractedLine = { cptCode: string | null; icdCodes: string[] | null; units: number | null; chargeAmount: number | null }
export type Extraction = {
  patient: { firstName: string | null; lastName: string | null; dateOfBirth: string | null; memberId: string | null } | null
  payerName: string | null
  dateOfService: string | null
  status: string | null
  denialReason: string | null
  lines: ExtractedLine[] | null
  billedAmount: number | null
  allowedAmount: number | null
  paidAmount: number | null
  suspiciousInstructions: boolean
  confidence: Record<string, number> | null
}
export type DocDetail = {
  id: string; originalFileName: string; contentType: string; sizeBytes: number; status: DocStatus
  claimId: number | null; uploadedAt: string; uploadedBy: string; reviewedBy: string | null
  reviewReasons: string[]; extraction: Extraction | null
}
export type UploadResult = { id: string; status: DocStatus; claimId: number | null; reviewReasons: string[] }

export type AlertSettings = {
  enabled: boolean
  errorAlerts: boolean
  throttleMinutes: number
  queueAlerts: boolean
  queueMaxItems: number
  queueMaxHours: number
}
export type AlertRecipient = { id: number; email: string; enabled: boolean; addedBy: string; addedAt: string }
export type AlertHistoryRow = { id: number; at: string; kind: string; subject: string; recipients: number; result: string }
export type ContactView = { channel: string; optedOut: boolean; phoneMasked: string; quietStartHour: number | null; quietEndHour: number | null; timeZone: string }
export type MessageLogRow = { id: number; at: string; kind: string; channel: string; claimId: number; status: string; errorCode: string | null }

