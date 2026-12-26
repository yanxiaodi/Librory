/** A failed API request. `detail` is the server's own explanation, when it sent one. */
export class ApiRequestError extends Error {
  constructor(message: string, public readonly status: number, public readonly detail?: string) {
    super(detail ?? message)
    this.name = 'ApiRequestError'
  }
}
