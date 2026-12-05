// UI-025 / SEC-UI-004: Razorpay Checkout. The script is added only when the user clicks "Pay now", never at start-up.
import type { components } from '@/api/schema'

export const CHECKOUT_SCRIPT = 'https://checkout.razorpay.com/v1/checkout.js'

interface CheckoutOptions {
  key: string
  order_id: string
  amount: number
  currency: string
  name: string
  description: string
  handler: () => void
  modal: { ondismiss: () => void }
}

declare global {
  interface Window {
    Razorpay?: new (options: CheckoutOptions) => { open: () => void }
  }
}

let loading: Promise<void> | undefined

function loadScript() {
  if (window.Razorpay) return Promise.resolve()
  loading ??= new Promise<void>((resolve, reject) => {
    const script = document.createElement('script')
    script.src = CHECKOUT_SCRIPT
    const fail = () => {
      // The next click tries again.
      loading = undefined
      script.remove()
      reject(new Error('checkout-unavailable'))
    }
    script.onload = () => (window.Razorpay ? resolve() : fail())
    script.onerror = fail
    document.head.append(script)
  })
  return loading
}

/**
 * Opens the checkout of an order. `onReturn(true)` after the browser reports success, `false` when it was closed
 * without one. Neither marks anything paid: only the server's webhook does (SEC-BE-011).
 */
export async function openCheckout(order: components['schemas']['RazorpayOrder'], onReturn: (reportedSuccess: boolean) => void) {
  await loadScript()
  let done = false
  const finish = (success: boolean) => {
    if (done) return
    done = true
    onReturn(success)
  }
  new window.Razorpay!({
    key: order.keyId,
    order_id: order.orderId,
    amount: order.amountPaise,
    currency: order.currency,
    name: 'Kalagee',
    description: `Invoice ${order.invoiceNumber}`,
    handler: () => finish(true),
    modal: { ondismiss: () => finish(false) },
  }).open()
}
