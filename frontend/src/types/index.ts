import { i18n } from '@/i18n'

export enum GameStatus {
  NotStarted = 0,
  Active = 1,
  Ended = 2,
}

export enum GameRole {
  Player = 0,
  Creator = 1,
  CoAdmin = 2,
}

export enum TagStatus {
  Pending = 0,
  Confirmed = 1,
  Denied = 2,
  Voided = 3,
}

export enum ConditionType {
  WithSpecificPerson = 0,
  Alone = 1,
  WithXPeople = 2,
  MundaneAction = 3,
  Custom = 4,
}

export enum BadgeType {
  FirstBlood = 0,
  Revenge = 1,
  Feud = 2,
  Vendetta = 3,
  FinalHour = 4,
  HatTrick = 5,
}

export interface PlayerDto {
  id: string
  email: string
  displayName: string
  avatarUrl?: string
}

export interface GamePlayerDto {
  playerId: string
  displayName: string
  email: string
  avatarUrl?: string
  role: GameRole
}

export interface AuthResponse {
  token: string
  player: PlayerDto
}

export interface SafeTimeBlockDto {
  id: string
  startTime: string
  endTime: string
}

export interface GameDto {
  id: string
  name: string
  inviteCode: string
  status: GameStatus
  createdAt: string
  scheduledEndAt?: string
  endedAt?: string
  maxPlayers: number
  basePointsPerTag: number
  confirmationTimeout: string
  assignmentCooldownMinutes: number
  playerCount: number
  participantCount: number
  isParticipating: boolean
  myRole: GameRole
  safeTimeBlocks: SafeTimeBlockDto[]
  maxRerollsPerPlayer: number
  comebackThresholdTags: number
  comebackBonusPoints: number
  comebackWindowHours: number
  revengeBonusPoints: number
  grudgeOfferExpiryHours: number
  finalStretchHours: number
  isHidden: boolean
}

export interface TargetDto {
  id: string
  displayName: string
  avatarUrl?: string
}

export interface ConditionDto {
  id: string
  type: ConditionType
  description: string
  targetPersonName?: string
  action?: string
  minPeople?: number
}

export interface AssignmentDto {
  id: string
  target: TargetDto
  conditions: ConditionDto[]
  assignedAt: string
  rerollsRemaining: number
  isRevenge: boolean
  canSwitchToRevenge: boolean
  revengeTarget?: TargetDto | null
  /** Every outstanding tagger the hunter may switch to, most recent first. */
  revengeCandidates?: RevengeCandidateDto[] | null
}

export enum FeedEventType {
  TagConfirmed = 0,
  TagDenied = 1,
  LeadChange = 2,
  BadgeAwarded = 3,
}

export interface FeedEntryDto {
  id: string
  type: FeedEventType
  text: string
  textNl?: string | null
  createdAt: string
  actorPlayerId?: string | null
  targetPlayerId?: string | null
}

export interface FeedPageDto {
  entries: FeedEntryDto[]
  hasMore: boolean
}

export interface PushSubscriptionDto {
  endpoint: string
  p256dh: string
  auth: string
}

export interface TagSubmissionDto {
  id: string
  assignmentId: string
  hunterId: string
  targetId: string
  conditionId: string
  condition?: {
    key: string
    params?: Record<string, string> | null
  }
  status: TagStatus
  submittedAt: string
  resolvedAt?: string
}

export interface BadgeCountDto {
  type: BadgeType
  count: number
}

export interface LeaderboardEntryDto {
  player: PlayerDto
  score: number
  tags: number
  badges: BadgeCountDto[]
}

export interface CreateGameRequest {
  name: string
  durationHours?: number
  maxPlayers?: number
  basePointsPerTag: number
  confirmationTimeoutMinutes: number
  assignmentCooldownMinutes?: number
  maxRerollsPerPlayer?: number
  conditionBonuses?: Record<ConditionType, number>
  safeTimeBlocks?: SafeTimeBlockDto[]
  comebackThresholdTags?: number
  comebackBonusPoints?: number
  comebackWindowHours?: number
  revengeBonusPoints?: number
  grudgeOfferExpiryHours?: number
  finalStretchHours?: number
}

/** Updates the game settings that can only be changed before the game starts. Omitted fields are left unchanged. */
export interface UpdatePreStartSettingsRequest {
  maxPlayers?: number
  basePointsPerTag?: number
  confirmationTimeoutMinutes?: number
  assignmentCooldownMinutes?: number
  maxRerollsPerPlayer?: number
  comebackThresholdTags?: number
  comebackBonusPoints?: number
  comebackWindowHours?: number
  revengeBonusPoints?: number
  grudgeOfferExpiryHours?: number
  finalStretchHours?: number
}

/** A player who tagged the hunter and has not been tagged back yet. */
export interface GrudgeCandidateDto {
  id: string
  displayName: string
  lastTaggedAt: string
}

export interface GrudgeOfferDto {
  /** The eligible targets, most recent tagger first. */
  candidates: GrudgeCandidateDto[]
  offeredAt: string
  expiresAt: string
}

/**
 * A revenge candidate with everything a picker row needs. Assignments carry the
 * avatar themselves; grudge offers are enriched with it by the view.
 */
export interface RevengeCandidateDto {
  id: string
  displayName: string
  avatarUrl?: string | null
  lastTaggedAt: string
}

export interface NextAssignmentAvailabilityDto {
  availableAt: string | null
  grudgeOffer?: GrudgeOfferDto | null
}

export interface SubmitTagRequest {
  assignmentId: string
  conditionId: string
}

export interface DevGame {
  id: string
  name: string
  inviteCode: string
  status: GameStatus
  playerCount: number
  createdAt: string
  scheduledEndAt?: string
}

export interface DevPlayer {
  playerId: string
  email: string
  displayName: string
  role: GameRole
  score: number
  isActive: boolean
  isParticipating: boolean
}

export interface DevAssignment {
  id: string
  hunterId: string
  hunterName: string
  targetId: string
  targetName: string
  status: number
  assignedAt: string
  conditions: ConditionDto[]
}

export interface DevTag {
  id: string
  assignmentId: string
  hunterId: string
  hunterName: string
  targetId: string
  targetName: string
  status: TagStatus
  submittedAt: string
  resolvedAt?: string
}

export interface PushSubscriptionDto {
  endpoint: string
  p256dh: string
  auth: string
}

export interface GameEvent {
  gameId: string
  type:
    | 'ScoreUpdated'
    | 'TagSubmitted'
    | 'TagResolved'
    | 'GameStarted'
    | 'GameEnded'
    | 'AssignmentChanged'
    | 'PlayerLeft'
  payload?: Record<string, unknown>
}

export function gameStatusLabel(status: GameStatus): string {
  switch (status) {
    case GameStatus.NotStarted:
      return i18n.global.t('status.game.notStarted')
    case GameStatus.Active:
      return i18n.global.t('status.game.active')
    case GameStatus.Ended:
      return i18n.global.t('status.game.ended')
  }
}

export function gameRoleLabel(role: GameRole): string {
  switch (role) {
    case GameRole.Player:
      return i18n.global.t('status.role.player')
    case GameRole.Creator:
      return i18n.global.t('status.role.creator')
    case GameRole.CoAdmin:
      return i18n.global.t('status.role.coAdmin')
  }
}

export function tagStatusLabel(status: TagStatus): string {
  switch (status) {
    case TagStatus.Pending:
      return i18n.global.t('status.tag.pending')
    case TagStatus.Confirmed:
      return i18n.global.t('status.tag.confirmed')
    case TagStatus.Denied:
      return i18n.global.t('status.tag.denied')
    case TagStatus.Voided:
      return i18n.global.t('status.tag.voided')
  }
}

export function conditionTypeLabel(type: ConditionType): string {
  switch (type) {
    case ConditionType.WithSpecificPerson:
      return i18n.global.t('status.conditionType.withSpecificPerson')
    case ConditionType.Alone:
      return i18n.global.t('status.conditionType.alone')
    case ConditionType.WithXPeople:
      return i18n.global.t('status.conditionType.withGroup')
    case ConditionType.MundaneAction:
      return i18n.global.t('status.conditionType.duringAction')
    case ConditionType.Custom:
      return i18n.global.t('status.conditionType.custom')
  }
}

export function isGameAdmin(role: GameRole): boolean {
  return role === GameRole.Creator || role === GameRole.CoAdmin
}

export function canStartGame(role: GameRole, status: GameStatus): boolean {
  return isGameAdmin(role) && status === GameStatus.NotStarted
}

export function canEndGame(role: GameRole, status: GameStatus): boolean {
  return isGameAdmin(role) && status === GameStatus.Active
}
